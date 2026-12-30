# Options shared by every provider

**English** | [繁體中文](../../zh-TW/guides/options.md)

Each built-in provider has its own options type. Any other OpenID Connect provider uses `OidcOAuth2Options`, and any other
OAuth2 provider `OAuth2Options`:

| Options type | Account |
|--------------|---------|
| `GoogleOAuth2Options` | [Google](../providers/google.md) |
| `FacebookOAuth2Options` | [Facebook](../providers/facebook.md) |
| `LineOAuth2Options` | [LINE](../providers/line.md) |
| `AzureOAuth2Options` | [Microsoft Entra ID](../providers/microsoft-entra-id.md) |
| `Auth0OAuth2Options` | [Auth0](../providers/auth0.md) |
| `OktaOAuth2Options` | [Okta](../providers/okta.md) |
| `GitHubOAuth2Options` | [GitHub](../providers/github.md) |
| `AppleOAuth2Options` | [Sign in with Apple](../providers/apple.md) |
| `OidcOAuth2Options` | [Any other OpenID Connect provider](../providers/openid-connect.md) |
| `OAuth2Options` | [Any other OAuth2 provider](../providers/other-oauth2.md) |

The settings that only one provider has, such as `Domain` of Auth0 and Okta, are described in that provider's document.

Every options type derives from `OAuth2OptionsBase`, which holds the settings below. Use it as the type of a variable or a
parameter that takes the options of any provider.

- `ClientId` and `RedirectUri` are required, except that `DeviceOAuth2Client` needs no `RedirectUri`. A client copies and checks the options when it is created, so later changes
  to them have no effect, and invalid options throw `ArgumentException` right away.
- Every endpoint must be an absolute `https` URI without a fragment. A query is kept, so an endpoint can carry a parameter of the
  provider, such as `https://tenant.auth0.com/authorize?audience=...`.
- `DeviceAuthorizationEndpoint` is the endpoint of a [sign-in with a device code](device-flow.md). Google, Microsoft Entra ID, Auth0,
  Okta and GitHub have it set, and `OidcOAuth2Options.FromDiscoveryAsync` reads it. Empty means that the provider does not
  support that sign-in, which matters to `DeviceOAuth2Client` only.
- `RevocationEndpoint` is the endpoint that [`RevokeTokenAsync`](results-and-errors.md#revoke-a-token) sends a token to. Google, LINE,
  Sign in with Apple, Auth0 and Okta have it set, and `OidcOAuth2Options.FromDiscoveryAsync` reads it. Empty means that the provider
  has none. When you replace the `TokenEndpoint` of a built-in provider, replace this one too: for these
  providers, a client refuses to send a token to a host other than that of the token endpoint. Another path
  of the same host is not noticed.
- `UsePkce` is `true` by default.
- `Issuer` and `RequireCallbackIssuer`, which only `OidcOAuth2Options` and `OAuth2Options` have, check which provider a redirect came from.
  See [Several providers](../providers/openid-connect.md#several-providers).
- `AuthorizationParameters` adds parameters to the authorization request, or to the request of a device code, after the provider's own, such as
  `access_type=offline` for [Google](../providers/google.md#tokens-and-users). A client refuses, when it is created, a name
  that the library or the provider sets itself, such as `state`, `redirect_uri` or `code_challenge`, whatever its case.
- `ClientAuthentication` chooses how the client secret reaches the token endpoint: in the request body (`ClientSecretPost`, the
  default) or in an HTTP Basic header (`ClientSecretBasic`). Set `ClientSecretBasic` for an application that the provider
  registered for `client_secret_basic` and that refuses the secret in the body. [Okta](../providers/okta.md) registers a web
  application that way unless told otherwise.
