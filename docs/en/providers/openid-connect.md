# Other OpenID Connect providers

**English** | [繁體中文](../../zh-TW/providers/openid-connect.md)

`OidcOAuth2Options` signs in with any provider that follows OpenID Connect, such as Keycloak, GitLab, AWS Cognito or
Authentik. [ADR-008](../../adr/adr-008-generic-openid-connect-provider.md) records the checks and the providers it was tested
with.

## Options

Read the endpoints from the provider's discovery document once, when the application starts, and use the options like any
other:

```csharp
var gitlab = await OidcOAuth2Options.FromDiscoveryAsync("https://gitlab.com");
gitlab.ProviderName = "GitLab";
gitlab.ClientId = "your-client-id";
gitlab.ClientSecret = "your-client-secret";
gitlab.RedirectUri = "https://localhost:7032/auth/callback";
builder.Services.AddOAuth2Client("GitLab", gitlab);
```

- `ProviderName` is required. Users are identified by it together with `UserId`, and two providers can give the same user ID
  to different people, so give each provider a name of its own and keep it. The name of a provider with options of its
  own, such as `Google` or `GitHub`, is refused in any case, and the web packages refuse a second client with the same name
  and another issuer.
- The `issuer` of the discovery document must equal the authority you pass, apart from a trailing slash. The request is not
  cached, so do not call it for each sign-in, and pass only an authority the application trusts.
- The endpoints and `Issuer` can also be set by hand. A provider without a user information endpoint leaves
  `UserInfoEndpoint` empty: the user then comes from the ID token of the sign-in, which needs `Issuer` and the `openid` scope.
- The default scopes are `openid profile email`, and the user name is the `name` claim, the given and family names, then
  `preferred_username` and then `nickname`.
- The options shared by every provider are described in [Options](../guides/options.md).

## Desktop and console applications

`LoopbackOAuth2Client` signs in as a public client, without the client secret, so the provider must accept a public client
with PKCE. Google refuses a desktop client that sends no client secret; use [`GoogleOAuth2Options`](google.md) for Google.

## .NET MAUI applications

`AppOAuth2Client` signs in with a custom scheme that the provider has registered for the client. See
[.NET MAUI applications](../guides/maui.md).

## Sign in with a device code

`OidcOAuth2Options.FromDiscoveryAsync` reads the device authorization endpoint when the discovery document lists one, and
`DeviceOAuth2Client` signs in with it. See
[Sign-in with a code on another device](../guides/device-flow.md).

- The provider must accept a public client for this grant, because the client secret is not sent.
- An address in the document that is not an absolute `https` URI without a fragment is treated as missing, so the other clients
  still sign in. `DeviceAuthorizationEndpoint` can also be set by hand.
- The ID token is checked as for every other sign-in.

## Web applications

Register the callback URL with the provider, and follow the guide for [ASP.NET Core](../guides/aspnetcore.md) or
[ASP.NET (System.Web)](../guides/aspnet-system-web.md).

An application that signs in with several providers trusts each of them with its sign-ins. A provider that is malicious or
compromised can have the user sign in at another of the application's providers and receive that sign-in's code at its own
token endpoint (a mix-up attack, RFC 9700, section 4.4). The library does not check which provider a callback came from.
What keeps such a code useless is that the other provider requires the client secret of the web application to redeem it,
and the PKCE code verifier of the sign-in it was issued for, so keep a client secret on every web client whose provider
allows one, keep `UsePkce` on, as it is by default, and add only providers you trust.

## Tokens and users

`UserId` is the `sub` claim. The library checks the ID token of each sign-in: its audience, and its issuer when `Issuer`
is set. See [Identifying users](../guides/identifying-users.md).

## Revoke a token

`OidcOAuth2Options.FromDiscoveryAsync` reads the revocation endpoint of a discovery document that lists one, and `RevokeTokenAsync` revokes a
token there. See [Revoke a token](../guides/results-and-errors.md#revoke-a-token).

- An address in the document that is not an absolute `https` URI without a fragment counts as missing, and the clients still sign
  in. `RevocationEndpoint` can also be set by hand.
- The client authenticates as it does at the token endpoint. The library does not read
  `revocation_endpoint_auth_methods_supported`.
- `LoopbackOAuth2Client`, `AppOAuth2Client` and `DeviceOAuth2Client` send no client secret, so the provider must accept a public client. Whether
  GitLab does was not tested.

## In the browser

`AppOAuth2Client` with `BrowserPopup.AuthenticateAsync` signs in when the provider accepts a public client with PKCE from the
browser and allows cross-origin requests to its token and user information endpoints. Register the callback page of
`Polhem.OAuth2.Wasm` as the redirect URI. `OidcOAuth2Options.FromDiscoveryAsync` reads the discovery document from the
browser as well, when the provider allows a cross-origin request for it. See [.NET in the browser](../guides/browser.md).

## Applications with a back end

An application with a back end of its own has the back end sign in: a web front end through the web sign-in, and a desktop or
mobile application through the back-end relay. See [Applications with a back end](../guides/separate-back-end.md).
