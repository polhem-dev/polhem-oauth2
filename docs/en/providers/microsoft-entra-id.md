# Microsoft Entra ID

**English** | [繁體中文](../../zh-TW/providers/microsoft-entra-id.md)

`AzureOAuth2Options` signs in with a Microsoft work, school or personal account through Microsoft Entra ID and OpenID
Connect. The provider name of its results is `Azure`.

## Options

- `ClientId` and `RedirectUri` are required. The options shared by every provider are described in
  [Options](../guides/options.md). The client ID is compared with the ID token as a GUID, so its case does not matter.
- Microsoft Entra ID uses the `common` tenant. An application registered for a single tenant sets `Tenant` to the tenant
  ID or domain name.

## Desktop and console applications

| Platform | Redirect URI | Port |
|----------|--------------|------|
| Mobile and desktop applications, registered as `http://localhost` | `http://localhost:0` | Ignored |

- This registration was tested on 2026-09-14, and the code was exchanged without the client secret
  ([ADR-004](../../adr/adr-004-system-browser-loopback.md)).
- URIs that only worked inside an embedded browser, such as `https://login.microsoftonline.com/common/oauth2/nativeclient`,
  do not work with the system browser.

## .NET MAUI applications

- iOS and Mac Catalyst register the iOS/macOS platform with the redirect URI `msauth.<bundle id>://auth`, or a custom URI
  under mobile and desktop applications.
- Android registers the Android platform with the package name and signature hash, and the redirect URI
  `msauth://<package>/<signature hash>`, or a custom URI.
- Microsoft Entra ID registers a custom scheme only with two slashes, as `<scheme>://<path>`.
- Microsoft asks a personal account to confirm that the application comes from a trusted source.

See [.NET MAUI applications](../guides/maui.md) and the tests in [ADR-006](../../adr/adr-006-app-sign-in.md).

## Sign in with a device code

Allow public client flows in the authentication settings of the application, and sign in with `DeviceOAuth2Client`. See
[Sign-in with a code on another device](../guides/device-flow.md).

- The error code when the user declines is `authorization_declined`, not `access_denied`.
- Microsoft Entra ID does not return `VerificationUriComplete`.
- An organization can block this flow with Conditional Access.
- Tested on 2026-12-28 with the `common` tenant: a personal account signed in and refreshed, and a work account signed in
  ([ADR-014](../../adr/adr-014-device-flow.md)). Microsoft's documentation says that a personal account may have to sign in a second time.

## Web applications

Register the callback URL as a redirect URI of the web platform, and follow the guide for
[ASP.NET Core](../guides/aspnetcore.md) or [ASP.NET (System.Web)](../guides/aspnet-system-web.md).

### Sign in with one tenant, and check it

`AzureOAuth2Options` does not check the issuer, so `UserInfo.Issuer` is null. An application for the users of one organization can use
`OidcOAuth2Options`, which refuses the ID token of any other tenant:

```csharp
var contoso = await OidcOAuth2Options.FromDiscoveryAsync("https://login.microsoftonline.com/<tenant ID>/v2.0");
contoso.ProviderName = "Contoso";
contoso.ClientId = "your-client-id";
contoso.ClientSecret = "your-client-secret";
contoso.RedirectUri = "https://localhost:7032/auth/callback";
contoso.RequireIdToken = true;
builder.Services.AddOAuth2Client("Contoso", contoso);
```

1. Register the application in the Microsoft Entra admin center for accounts in this organizational directory only.
2. Add the callback URL as a redirect URI of the web platform, and create a client secret. It expires, so replace it in time.
3. Use the directory (tenant) ID, a GUID. `common` and `organizations` do not work, because their issuer is a template. Do not use a domain name either: the
   issuer in the discovery document has the ID, so `FromDiscoveryAsync` refuses it.

A sign-in to a real tenant this way was tested on 2027-01-02 ([ADR-018](../../adr/adr-018-client-source.md)).

## Tokens and users

- Microsoft Entra ID issues a refresh token when `Scopes` includes `offline_access`.
- `UserId` is the `sub` claim, which is different for each application the user signs in to. The `oid` claim of
  `Token.IdToken` is the same in every application, for an application that needs that; validate the token first.

## Revoke a token

Microsoft Entra ID has no revocation endpoint of RFC 7009, so `RevokeTokenAsync` throws `NotSupportedException`. The
[`revokeSignInSessions`](https://learn.microsoft.com/graph/api/user-revokesigninsessions) action of Microsoft Graph is no replacement: it ends the
refresh tokens of **every** application of the user, needs a permission of its own, and does not support personal accounts. To sign out of your
application, delete the tokens that it stored.

## In the browser

Register the single-page application platform with the callback page of `Polhem.OAuth2.Wasm`, such as
`https://app.example.com/_content/Polhem.OAuth2.Wasm/callback.html`. The code is exchanged with PKCE and without the client secret, and Microsoft Entra ID allows the request from the
browser: it signed in and refreshed its tokens in Chrome on 2026-12-13
([ADR-012](../../adr/adr-012-browser-sign-in.md)). Entra ID's documentation gives a refresh token issued to a single-page
application a lifetime of 24 hours. See [.NET in the browser](../guides/browser.md).

## Applications with a back end

An application with a back end of its own has the back end sign in: a web front end through the web sign-in, and a desktop or
mobile application through the back-end relay. See [Applications with a back end](../guides/separate-back-end.md).
