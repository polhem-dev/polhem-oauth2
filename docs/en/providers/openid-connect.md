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
- `Issuer` is compared with the ID token, and with the redirect: see [Several providers](#several-providers).
- The endpoints and `Issuer` can also be set by hand. A provider without a user information endpoint leaves
  `UserInfoEndpoint` empty: the user then comes from the ID token of the sign-in, which needs `Issuer` and the `openid` scope.
- `RequireIdToken` fails a sign-in without an ID token. Set it when the application uses `UserInfo.Issuer`, as in
  [Issuer and subject](../guides/identifying-users.md#issuer-and-subject).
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

An application that signs in with more than one provider should also read the next section.

## Several providers

A provider that is malicious or compromised can send the user on to another provider of your application, and receive that provider's
code at its own token endpoint (a mix-up attack, RFC 9700, section 4.4). PKCE does not prevent it, because the code verifier is sent
together with the code. This concerns every kind of application: web, desktop and mobile.

The library stops the attack when the redirect names its issuer in the `iss` parameter (RFC 9207). It compares the value with
`Issuer` before it sends the code, and the sign-in fails when they differ.

- **Set `Issuer`**, or let `FromDiscoveryAsync` set it. Without it nothing is checked. It must be exactly the value that the provider sends,
  including a trailing slash.
- **`RequireCallbackIssuer`** also refuses a redirect without `iss`. `FromDiscoveryAsync` sets it when the discovery document has
  `authorization_response_iss_parameter_supported`. Set it yourself for a provider that sends the parameter without announcing it, and set it back to
  `false` for one that announces it and does not send it.
- The built-in providers, such as Google, are not checked, because the code of a sign-in with Google goes only to Google.

One case stays open: the redirect has no `iss`, because the other provider does not send it, and `RequireCallbackIssuer` is off. So keep a client
secret on every web client whose provider allows one, because the malicious provider does not know it, and add only providers you trust.
[ADR-017](../../adr/adr-017-callback-issuer.md) records the reasons.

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
