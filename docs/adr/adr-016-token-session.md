# ADR-016: Keep users signed in with a token session of its own

**English** | [繁體中文](adr-016-token-session.zh-TW.md)

## Status

Accepted (2026-12-28) for 1.9.0 ([#104](https://github.com/polhem-dev/polhem-oauth2/issues/104)). "Test results" records what was
tested, and what was not.

## Context

The clients return tokens and keep nothing. An application that calls an API for longer than an access token lasts has to store the
tokens, refresh them in time, share one refresh between parallel requests, and tell a lost connection from a sign-in that has ended.
The mistakes are easy to make and hard to notice: **a provider such as GitHub invalidates the old refresh token as soon as it issues a
new one**, so an application that stops at the wrong moment, or refreshes twice at once, signs its user out.

## Decision

### A type of its own, with the refresh as a function

- `TokenSession` holds the tokens of one user of one client. It takes the refresh as a function, usually `client.RefreshTokenAsync`, so it
  works with every client, with every provider, and with a source of tokens that is not OAuth2.
- The clients stay without state. One of them can serve many users, and state in it would mix their tokens.
- The compiler cannot see that a session got the function of the wrong client. A common interface of the clients would not either.
- Web applications are not covered. A server keeps the tokens of many users and shares them between servers, which needs a
  distributed lock and another design.

### One refresh at a time, which nobody can cancel

- Callers that need a new token share one refresh. **A caller that cancels ends only its own wait.** The provider may already have
  invalidated the old refresh token, so the refresh runs to its end and its result is kept.
- The new tokens go into memory, then into the store, and then to the callers.
- A sign-in or a sign-out starts a new generation, and the result of a refresh of an older one is dropped. Otherwise a refresh that ends
  after a sign-out would bring the tokens back.
- A response without a refresh token or a scope keeps the earlier one.
- A refresh that ends must not overwrite what another process did meanwhile, so the store is read again before the new tokens are written. A
  store that cannot be read then, or holds a damaged text, gets them all the same: losing the new refresh token would be worse.
- After a failed write the newest tokens are only in memory. Until a write succeeds, only another sign-in or the text of a later version in the
  store replaces them. An empty store does not, because the failed write may have emptied it, so a sign-out in another process can go unnoticed
  then.
- The token is refreshed 5 minutes before it expires, but not before half of its lifetime has passed, so a token that lasts 5 minutes is
  not refreshed for every request. Without an expiration time it is used until an API refuses it.
- `refresh_token_expires_in` is not read. The provider decides, which costs one request and does not depend on the clock of the device.

### Failures

`GetAccessTokenAsync` returns a token or throws, as a refresh does (ADR-003).

| Case | Behavior | Tokens |
|------|----------|--------|
| Nobody is signed in, or the access token has expired and there is no refresh token | `SignInRequiredException` | An expired one is deleted |
| The provider refuses the refresh token: `invalid_grant`, or `bad_refresh_token` of GitHub | `SignInRequiredException`, and `Changed` occurs | Deleted |
| No connection, a timeout, a server error, or a response that is not JSON | The old access token while it is valid, without another attempt for 10 seconds; the exception after that | Kept |
| Another OAuth2 error, such as `invalid_client` | The same | Kept, because a wrong setting must not sign the user out |
| The store does not keep the new tokens | The new token, and `OnStoreError` gets the exception | New in memory, old in the store |
| The store cannot be read at first | The exception of the store. The next call reads it again | Unchanged |
| The store cannot be read again before a refresh | As for no connection, because another process may have used the refresh token | Kept |

- After a failed refresh, an access token that an API has just refused is not returned again.
- `IsSignInRequired` adds the error codes of other providers.
- Without a client secret, GitHub refuses a refresh token with `incorrect_client_credentials`, which it also answers when a required secret is
  missing. The session does not know whether the application sends a secret, so this code is not built in: a wrong secret could sign out every
  user. The GitHub document tells applications without a secret to add it.
- `SignInRequiredException` derives from `OAuth2Exception`, so code that catches that one still works.

### The application decides where the tokens are kept

- `ITokenStore` reads, writes and deletes one text. The library ships no implementation: a key store of each platform would be a dependency to
  maintain, and the documentation has short examples instead.
- The library owns the format, JSON with a version. A random identifier stays the same while the tokens of one sign-in are refreshed, which
  tells newer tokens of a user from the sign-in of somebody else. The ID token is left out: it is large, holds personal data, and a refresh does not need it.
- Text that is damaged or comes from a later version counts as signed out and is left alone until the next sign-in, so going back to an
  earlier version of the application destroys nothing.

### Several processes

- Before a refresh, and after the provider refused the refresh token, the session reads the store again and takes over tokens that another
  process has written. When they are gone, the other process has signed out. When they come from another sign-in, `Changed` occurs, because
  the user may be another one.
- **This makes the race shorter, not impossible.** Two processes that refresh at the same moment can still end the sign-in for
  both, because the one that is refused empties the store and the other one cannot tell that from a sign-out. Bringing tokens back after a
  sign-out would be worse. A
  sign-out at the moment in which another process writes can leave its tokens in the store. An application
  that needs more takes a lock of its own, or signs in once for each process.

### The handler sends the token only to named origins

- `TokenSessionHandler` requires the origins that may get the token: scheme, host and port, `https` only. A request to another one throws
  instead of going out without a token, which would look like an unexplained 401.
- It always replaces the `Authorization` header. A retry outside the handler sends the same request again, and nothing would tell the
  application's header from the one of the last attempt.
- After a 401 it refreshes and sends the request once more. A second 401 is returned, and the user stays signed in, because only the token
  endpoint can tell that a sign-in has ended. A token that is less than a minute old is not refreshed, or an API that always answers 401
  would cause a refresh for each request.
- **A request that was redirected is not sent again.** .NET changes the address of the request when it follows a redirect, so the new token
  would go to the host that the redirect named. The handler compares the address, the method and the content before and after.
  In the browser .NET does not report the redirect. The request keeps its address there, so it is repeated at the API, and the browser leaves the
  token out of the redirect again.
- **A request of one user is not sent with the token of the next**, who may have signed in while the request waited for a token or was on its
  way. The first throws `SignInRequiredException`, the second returns the 401.
- A body is sent again only when it can be read twice. The handler does not copy a stream into memory; it refreshes, and returns the 401.
- The synchronous `HttpClient.Send` throws `NotSupportedException`, because it would leave out the token.

### Signing out

- `SignOutAsync` deletes the tokens on this device. It does not revoke them (ADR-015).
- `RevokeAndSignOutAsync` signs out locally first and revokes after that, so a user without a connection can still sign out. It revokes only the
  sign-in that it ended. Like `SignOutAsync` it empties the store, also when another process has signed in again there. When a refresh
  is running, it waits for it and revokes the new token. When the revocation fails, no token is left to try again with.

### Time

`TokenSessionOptions.TimeProvider` lets an application test with a clock of its own. On `netstandard2.0`, which .NET Framework uses, it comes from
the package `Microsoft.Bcl.TimeProvider`, a new dependency there.

## Consequences

- An application keeps its users signed in with a store and two calls, and the same way on every platform.
- When a response with new tokens is lost on its way, or the process ends before they are stored, the user signs in again. Nothing on the
  side of the client can prevent that.
- A refresh ends at the timeout of the client's `HttpClient`. With an infinite one, callers can wait forever.
- An API behind the handler that answers 401 for reasons of its own costs at most one refresh a minute.

## Test results

- Unit tests cover each row of the table, cancellation, parallel callers, a sign-out and a sign-in during a refresh, two sessions on one store,
  damaged and later stored text, and that no exception and no `ToString` contains a token. They use each of the four clients and
  `OAuth2Options`.
- Redirects were tested with the default handler of each platform, to another host and to another port, with a 200 and a 401 behind the
  redirect. **None of them sent the token along**, and no new token reached the other host after a refresh:

  | Where | How |
  |-------|-----|
  | .NET 8 and .NET 10, .NET Framework 4.8 | Unit tests with two local HTTPS servers |
  | Android, iOS, Mac Catalyst, Windows | The same tests on the device, and the fake provider |
  | Chromium, Firefox, WebKit | The fake provider, from another origin |

- The fake provider issues tokens that change with every refresh and invalidates the old ones at once. The device and browser tests refresh,
  repeat a request after a 401, and revoke.
- GitHub, with a GitHub App and without a client secret, on 2026-12-29: two refreshes through a session succeeded, each with a new refresh
  token, and the API accepted the tokens. A used refresh token and a made-up one both got `incorrect_client_credentials`.
- Google, with a device client, on 2026-12-29: two refreshes through a session succeeded. Neither response had a refresh token, so the session
  kept the first one, and the API accepted the tokens.
- **Not tested with a real provider yet:** the code with which GitHub refuses a refresh token when a client secret is sent. Its documentation of the refresh does not list `bad_refresh_token`.
