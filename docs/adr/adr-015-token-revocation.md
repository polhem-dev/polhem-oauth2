# ADR-015: Revoke a token only when the application asks

**English** | [繁體中文](adr-015-token-revocation.zh-TW.md)

## Status

Accepted (2026-12-28) for 1.9.0 ([#103](https://github.com/polhem-dev/polhem-oauth2/issues/103)). "Test results" records what was
tested, and what was not.

## Context

**Revoking one token of Google removes everything that the user granted to the whole Google Cloud project.** Every client of the project
loses its access, on every device. A method that revokes a token can therefore do far more than its name suggests.

Applications still need one. A user unlinks an account, or deletes it, and Apple asks an application to revoke the user's tokens then
(guideline 5.1.1(v) of the App Store Review Guidelines). RFC 7009 defines an endpoint for it, but the providers differ:

| Provider | Endpoint |
|----------|----------|
| Google, Sign in with Apple, Okta | RFC 7009. Apple requires the signed client secret |
| Auth0 | RFC 7009, for a refresh token only |
| LINE | Its own parameters: `access_token` instead of `token`. It accepts `refresh_token` as well, which its documentation does not mention |
| GitHub | A REST API with the client secret in HTTP Basic authentication |
| Facebook | A Graph API request that removes the permissions of the user |
| Microsoft Entra ID | None. An action of Microsoft Graph ends the refresh tokens of every application of the user |

## Decision

### Only on request

- No part of the library revokes a token on its own, not at a sign-out and not when a token is replaced.
- The documentation puts the effect at Google first, and names unlinking and deleting an account as the uses.

### One method on every client

- `OAuth2Client`, `LoopbackOAuth2Client`, `AppOAuth2Client` and `DeviceOAuth2Client` have `RevokeTokenAsync(token, kind)`.
- The kind is required. It becomes the `token_type_hint` of the standard request and the name of the parameter for LINE, and it makes
  the caller decide which token to revoke. The documentation recommends the refresh token.
- The client authenticates as it does for a refresh. A public client sends the client secret only to a provider that requires it from one
  (ADR-004). `revocation_endpoint_auth_methods_supported` of a discovery document is not read, which is a known limitation.

### The endpoint is optional

- `OAuth2OptionsBase.RevocationEndpoint` follows the rules of the device authorization endpoint (ADR-014): empty by default, checked when a client
  is created, read from a discovery document, and left out when the document has a value that is not valid.
- Without an endpoint the method throws `NotSupportedException`, as a refresh does for Facebook.
- When the token endpoint of a built-in provider was moved to another host and the revocation endpoint was not, the method throws
  `InvalidOperationException` and sends nothing. The token, and perhaps the client secret, would otherwise go to the public provider. The
  client is still created, because options written before 1.9 have to keep signing in.

### GitHub, Facebook and Microsoft Entra ID are not supported

- The API of GitHub needs the client secret, which the applications that use the device flow do not have, and asks the caller to choose between one
  token and the whole grant. A back end that has the secret can call it in a few lines.
- `/credentials/revoke` of GitHub needs no secret, but it is meant for reporting leaked credentials and notifies their owner.
- What Microsoft Graph offers affects other applications.

### Failures

The method has no result type (ADR-003): it completes or throws.

| Case | Behavior |
|------|----------|
| A status from 200 to 299 without an error code | Completes. RFC 7009 asks for 200 also when the token was already invalid |
| A status from 200 to 299 or status 400, with the error code `invalid_token` | Completes, because the purpose is achieved. Google answers so for a token that is already invalid. With another status the code can come from a gateway that refused the request (RFC 6750) |
| Another error code, also with a status from 200 to 299 | `OAuth2Exception`. RFC 7009 gives the body of a success no meaning, but the application must not report a token as revoked that may still be valid. `invalid_grant` and `invalid_request` of LINE and `unauthorized_client` of GitLab can mean an invalid token or a wrong setting, so they are not taken for a success |
| No connection, a response that broke off or is too large, status 503, or an unsuccessful status without an error code | `HttpRequestException`. The token may still be valid. Status 503 counts whatever its body says (RFC 7009, section 2.2.1) |
| A timeout or a cancellation | `OperationCanceledException`. The token may already be revoked |

- The request is not repeated. The caller knows whether it still has the token and whether trying again makes sense.
- The library puts the token in no exception. It travels only in the body of the request. The error code and the description are
  the provider's text.
- `WebException`, with which .NET for Android reports a lost connection, becomes an `HttpRequestException`, as in ADR-014.

## Consequences

- An application revokes a token with one call, whichever of the supported providers issued it.
- An `HttpClient` of the application should not follow redirects. One could send the token, and the client secret, to another
  address, whose answer could look like a success.
- In a browser, a provider can revoke the token and the application still gets an `HttpRequestException`, because the browser sends such
  a request without asking first and keeps the answer from the page unless the provider allows it. Google allowed it in the test, while its
  documentation says that the endpoint does not support cross-origin requests.
- A wrong endpoint that answers with status 200 and no error code looks like a success. RFC 7009 gives the response nothing else to
  check.
- To delete an account that signs in with Apple, the back end needs the refresh token from the sign-in, so it has to store it then.

## Test results

- Unit tests cover the request for each kind of provider and client, each row of the table above, and that no exception contains the
  token.
- The fake provider of the tests revokes a refresh token in its Auth0, OpenID Connect and OAuth2 modes and with the parameters of
  LINE. The device tests check that the token no longer refreshes afterwards.
- The browser tests revoke a token from another origin in Chromium, Firefox and WebKit.
- LINE was tested on 2026-12-28 with two sign-ins of one user, from .NET 10 on macOS, with `LoopbackOAuth2Client` and a client secret:

  | Revoked | Result |
  |---------|--------|
  | The refresh token | Completed. The access token (401 from the profile endpoint) and the refresh token (`invalid_grant`) no longer worked, and the other sign-in did |
  | The access token | Completed. The access token no longer worked, and the refresh token still returned a new one |
  | The same refresh token again | `OAuth2Exception` with `invalid_grant` |
  | The same access token again | Completed |
  | A text that is not a token, as either kind | `OAuth2Exception` with `invalid_request` |

  The endpoint sends `Access-Control-Allow-Origin: *`, also in the answer to a preflight request. No browser was used.
- Google was tested on 2026-12-28 with one user and two desktop clients of one project, made for the test, in the same way:

  | Revoked | Result |
  |---------|--------|
  | The refresh token of the first client | Completed. The access tokens (401 from the user information endpoint) and the refresh tokens (`invalid_grant`) of **both** clients no longer worked, at once and after a minute |
  | The access token, after a new sign-in | Completed. The access token and its refresh token no longer worked 30 seconds later |
  | The same refresh token again, and a text that is not a token | Completed |

  The endpoint sends `Access-Control-Allow-Origin` with the origin of the request, also in the answer to a preflight request. No
  browser was used.
- **Not tested with a real provider yet:** Sign in with Apple, Auth0, Okta and every other provider. Open in particular is whether
  GitLab accepts a client without a secret.
