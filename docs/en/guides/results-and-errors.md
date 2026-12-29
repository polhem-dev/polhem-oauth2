# Results, tokens and errors

**English** | [繁體中文](../../zh-TW/guides/results-and-errors.md)

A sign-in returns an `AuthorizationResult`, whether it succeeds or fails. This document describes what the result holds, how
to refresh and [revoke](#revoke-a-token) its tokens, and which errors are thrown instead.

- A successful result has `ProviderName`, `UserInfo` and `Token`; a failed result has `Exception`.
- `AuthorizeAsync` of `LoopbackOAuth2Client`, `AppOAuth2Client` and `DeviceOAuth2Client` returns a `TokenAuthorizationResult` instead, with the
  tokens and no user, for an application that only calls an API ([Google](../providers/google.md#google-apis-without-signing-the-user-in)
  has an example).
- `CallbackParameters` holds the parameters of the redirect other than `code`, `state`, `error` and `error_description`,
  such as `picked_file_ids` of Google's picker. `LoopbackOAuth2Client` and `AppOAuth2Client` fill it; `OAuth2Client` leaves
  it empty, because the application reads the redirect itself, and so does `DeviceOAuth2Client`, which has no redirect.
- `Token` holds the access token, and the refresh token, ID token, lifetime and scopes when the provider returns them.
  `RefreshTokenAsync` on a client obtains new tokens. Keep the refresh token of the latest response, because some providers
  issue a new one each time, or let a [`TokenSession`](keeping-users-signed-in.md) refresh and store the tokens of an application on the
  user's device.
- Whether a provider issues a refresh token depends on the provider and on the request; each provider's document says when,
  under "Tokens and users": [Google](../providers/google.md#tokens-and-users),
  [Facebook](../providers/facebook.md#tokens-and-users), [LINE](../providers/line.md#tokens-and-users),
  [Microsoft Entra ID](../providers/microsoft-entra-id.md#tokens-and-users), [Auth0](../providers/auth0.md#tokens-and-users),
  [Okta](../providers/okta.md#tokens-and-users), [GitHub](../providers/github.md#tokens-and-users),
  [Sign in with Apple](../providers/apple.md#tokens-and-users),
  [other OpenID Connect providers](../providers/openid-connect.md#tokens-and-users).
- `Exception` holds only the failures a sign-in is expected to produce, such as a failed HTTP request, a state that does
  not match, or an error from the provider. Configuration and programming errors, such as an unregistered client name, are
  thrown. [Sign-in with a code on another device](device-flow.md#results) lists the failures of `DeviceOAuth2Client`, such as a
  `TimeoutException` for an expired code. See [ADR-003](../../adr/adr-003-exception-semantics.md).
- An `OAuth2Exception` that says that the issuer of the redirect is not the expected one, or that the redirect does not name it, comes from the
  check for [several providers](../providers/openid-connect.md#several-providers). When it occurs in every sign-in, compare `Issuer`
  with the `issuer` of the provider's discovery document.
- An error from the provider is an `OAuth2Exception`: `Error` holds the error code, such as `access_denied`, and
  `ErrorDescription` the provider's text. Anyone who sends the user a link can set the values of an error in a redirect,
  so encode them before showing them. Some providers report errors of their token endpoint in a form of their own, which
  becomes an `OAuth2Exception` all the same; [Facebook](../providers/facebook.md#errors) and
  [GitHub](../providers/github.md#errors) describe theirs.

## Revoke a token

**With Google, revoking one token removes everything that the user granted to the whole Google Cloud project.** The user has to
authorize the application again on every device, and so does every other client of the same project. Do not revoke a token when
a user only signs out of one device: delete the stored tokens there instead, as `SignOutAsync` of a
[`TokenSession`](keeping-users-signed-in.md#signing-out) does. Revoke when the user unlinks the account or deletes
it in your application. The library never revokes a token on its own.

`RevokeTokenAsync` of `OAuth2Client`, `LoopbackOAuth2Client`, `AppOAuth2Client` and `DeviceOAuth2Client` revokes a token at the
provider (RFC 7009):

```csharp
if (token.RefreshToken is { } refreshToken)
    await client.RevokeTokenAsync(refreshToken, TokenKind.RefreshToken);
else
    await client.RevokeTokenAsync(token.AccessToken, TokenKind.AccessToken);
```

Revoke the refresh token when there is one, as above. Most providers then end the access tokens that came from it as well, but some
let an access token that was already issued work until it expires. For Auth0, leave out the `else` branch: it does not document what
happens to an access token sent there.

| Provider | Support |
|----------|---------|
| [Google](../providers/google.md#revoke-a-token) | Both kinds, with the effect described above. In a browser, see the [limit](../providers/google.md#revoke-a-token) |
| [LINE](../providers/line.md#revoke-a-token) | Both kinds. Revoking an access token leaves the refresh token valid |
| [Auth0](../providers/auth0.md#revoke-a-token) | A refresh token only |
| [Okta](../providers/okta.md#revoke-a-token) | Both kinds |
| [Sign in with Apple](../providers/apple.md#revoke-a-token) | Both kinds, from the back end |
| [Other OpenID Connect providers](../providers/openid-connect.md#revoke-a-token) | When the discovery document names a revocation endpoint |
| [Other OAuth2 providers](../providers/other-oauth2.md#revoke-a-token) | When you set `RevocationEndpoint` |
| [GitHub](../providers/github.md#revoke-a-token), [Facebook](../providers/facebook.md#revoke-a-token), [Microsoft Entra ID](../providers/microsoft-entra-id.md#revoke-a-token) | Not supported: `NotSupportedException`. Each has an API of its own that you can call |

The method returns nothing. It completes when the provider accepted the request, or reported with `invalid_token`, and status 400 or a success status, that
the token is already invalid. Otherwise it throws:

| Exception | What happened |
|-----------|---------------|
| `OAuth2Exception` | The provider answered with another error code, even with a success status. Some providers, LINE among them, also answer that way for a token that is already invalid, which cannot be told apart from a wrong setting |
| `HttpRequestException` | The provider could not be reached, its response broke off, or it answered 503 or without an error code. **The token may still be valid** |
| `OperationCanceledException` | The request timed out or was canceled. **The token may already be revoked** |
| `NotSupportedException` | The options have no `RevocationEndpoint` |
| `InvalidOperationException` | The token endpoint of a built-in provider was replaced and its `RevocationEndpoint` was not, so the token would go to another host |

A failed request is not repeated. Calling the method again with the same token is safe. The library puts no token in an exception, but
`Error`, which is part of the message, and `ErrorDescription` are the provider's text.

With an `HttpClient` of your own, turn off redirects in its handler with `AllowAutoRedirect = false`. A redirect can
send the token, and the client secret, to another address, whose answer could also look like a success although nothing was revoked. [ADR-015](../../adr/adr-015-token-revocation.md) records the reasons and
what was tested.
