# ADR-014: Sign in with a device code through a client of its own

**English** | [繁體中文](adr-014-device-flow.zh-TW.md)

## Status

Accepted (2026-12-28) for 1.9.0 ([#102](https://github.com/polhem-dev/polhem-oauth2/issues/102)). "Test results" records what was
tested, and what was not.

## Context

`LoopbackOAuth2Client` needs a browser on the same computer, and `AppOAuth2Client` a redirect to the application. A terminal on a remote host,
a container or a television has neither. RFC 8628, the device authorization grant, covers them: the application shows a code, the user
enters it in a browser on any device, and the application polls the token endpoint.

It also covers GitHub on a mobile device. GitHub refuses a code exchange without the client secret (ADR-006), but asks for none in
this flow. Polhem MD signs in to GitHub that way with code of its own.

## Decision

### A client of its own

- `DeviceOAuth2Client` has `SignInAsync`, `AuthorizeAsync` and `RefreshTokenAsync`, like the other public clients. A method on
  `LoopbackOAuth2Client` was rejected: that client requires a redirect URI, which this flow does not have.
- The application gets the code through a function that it passes, instead of a pair of methods to start and to wait. The secret
  `device_code` then never leaves the library, and one call returns one result.
- It is a public client. The client secret is sent only to a provider that requires it from a public client (Google, GitHub
  when one is set, or `RequiresClientSecret`), as `LoopbackOAuth2Client` does. For such a provider it goes to the device authorization endpoint as well,
  as RFC 8628, section 3.1, asks.

### The endpoint is optional

- `OAuth2OptionsBase.DeviceAuthorizationEndpoint` is empty by default, which means that the provider does not support the flow. Google,
  Microsoft Entra ID, Auth0, Okta and GitHub have it set.
- A value that is set is checked like the other endpoints when a client is created. `OidcOAuth2Options.FromDiscoveryAsync` treats
  a value of the document that fails the check as missing, because the document of a provider that signs in today must not begin to
  fail for an endpoint that sign-in does not use.
- `DeviceOAuth2Client` refuses the options of a built-in provider whose token endpoint and device authorization endpoint are on different
  hosts. Options written before 1.9 for GitHub Enterprise Server, for example, replace only the other endpoints, and would
  send its client secret to github.com.

### Polling

- The client waits for the interval before each request, including the first. An interval that is missing, zero or unreadable is 5
  seconds. `slow_down` adds 5 seconds, or takes the interval of the response when that is longer.
- The error code decides, not the status code: providers answer a pending sign-in with 200, 400, 403 or 428.
- A lost connection, a timeout, a response that is not JSON and a server error do not end the sign-in. Each wait is then twice as long as the
  one before, up to a minute and never shorter than the interval, until the provider answers again.
- An unreadable response is not told apart by its status code, so a wrong token endpoint is polled until the code expires. An error code that
  the client does not know ends the sign-in, also with status 429.
- The end of the code is read from the clock and not added up from the waits, because an application can be suspended while the user is
  in the browser. No request is made after it, so a clock that is set forward by more than the life of the code ends the sign-in.
- The time source is internal. `TimeProvider` would need a new dependency on .NET Standard 2.0, and no application needs to replace the clock here.

### Failures

These become a failed result, and any other exception propagates (ADR-003):

| Cause | Exception |
|-------|-----------|
| The user declined, or the provider returned another error that ends the sign-in | `OAuth2Exception` with the provider's code: `access_denied`, or `authorization_declined` from Microsoft Entra ID |
| A response without a required value, a verification address that is not `https`, or an ID token that fails the checks of ADR-008 | `OAuth2Exception` |
| The code expired, by the clock or by `expired_token` | `TimeoutException`, with the last failure as its inner exception |
| The caller canceled | `OperationCanceledException` |
| The code could not be requested, or the user could not be read after the approval | As in `OAuth2Client.CompleteAuthorizationAsync` |

### Phishing

An attacker can start a sign-in and talk a user into entering its code (RFC 8628, section 5.4). No check in the library can tell that
apart from a real one, so it does what remains:

- The documentation puts the clients that use a redirect first, and says to start this flow only at the request of the user.
- The verification address must be `https`, because applications are likely to open it. A `verification_uri_complete` that is not is dropped.
- A user code with a control character is refused, because a terminal would obey it.
- The library opens no browser and copies no code.

## Out of scope

- .NET in the browser. Most providers refuse the requests from another origin, and a popup signs in there (ADR-012).
- The device flow of Facebook, which does not follow RFC 8628.
- Drawing a QR code. `VerificationUriComplete` is the text for one.

## Consequences

- Terminal, remote and television applications sign in with every provider that has the endpoint, and an application without a back
  end signs in to GitHub without shipping a secret.
- A sign-in can take as long as the code is valid, so an application offers a way to cancel.
- An `HttpClient` of the application needs a finite timeout. A request that never ends would keep the client from noticing that the code expired.

## Test results

- Unit tests with a clock of their own cover the intervals, the back-off, the expiry after a suspension and each row of the table above.
- The fake provider of the tests answers the flow in its Auth0, OpenID Connect, OAuth2 and GitHub modes, and simulates waiting,
  `slow_down`, a refusal, an expiry, a lost connection and a server error.
  On 2026-12-28 those sign-ins succeeded on an iOS 27.0 simulator and an Android 15 emulator.
- On the same simulator the application was sent to the background during a sign-in, which stopped its requests. A sign-in that was approved
  meanwhile completed with the first request after the return, and one whose code expired meanwhile ended with a `TimeoutException`
  at the return. This was done by hand and is not part of the automated tests.
- Polhem MD's own device flow for GitHub was replaced with `DeviceOAuth2Client` in a trial on 2026-12-28, which was not merged. Its GitHub tests passed,
  after the one test that replaces the clock was changed to measure the time between the requests.
- On 2026-12-28 `DeviceOAuth2Client` signed in to three real providers from .NET 10 on macOS:

| Provider | Result |
|----------|--------|
| GitHub, with a GitHub App that expires user tokens | A sign-in and a refresh succeeded with no client secret. The refresh returned a new refresh token |
| Google, with a client of the type TVs and Limited Input devices | A sign-in and a refresh succeeded with the client secret, which the device authorization endpoint accepted. Google returned an ID token, and a refresh token without `access_type=offline`. Without the secret it issued a code, but refused the first poll with `invalid_request` |
| Microsoft Entra ID, `common` tenant, no client secret | A personal account signed in and refreshed; a work account signed in. Both received an ID token. A refusal returned `authorization_declined` |

- **Not tested with a real provider:** the refresh with a work account of Microsoft Entra ID, a refusal at GitHub and Google, a GitHub OAuth
  App, and Auth0 and Okta entirely.
