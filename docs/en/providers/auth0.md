# Auth0

**English** | [繁體中文](../../zh-TW/providers/auth0.md)

`Auth0OAuth2Options` signs in with an Auth0 tenant through OpenID Connect. The provider name of its results is `Auth0`.

## Options

- `Domain`, `ClientId` and `RedirectUri` are required. `Domain` is the host name of the tenant, such as
  `your-tenant.auth0.com`, with or without `https://`. The options shared by every provider are described in
  [Options](../guides/options.md).
- An endpoint can carry a parameter of Auth0 in its query, such as `https://tenant.auth0.com/authorize?audience=...`.

## Desktop and console applications

| Application type | Redirect URI | Port |
|------------------|--------------|------|
| Native | `http://127.0.0.1:53682/callback` | Must match |

This registration was tested on 2026-09-14, and the code was exchanged without the client secret
([ADR-004](../../adr/adr-004-system-browser-loopback.md)).

## .NET MAUI applications

Register a custom scheme as an allowed callback URL of a Native application; it signed in on iOS, Mac Catalyst and Android.
Auth0 marks a custom scheme as a non-verifiable callback URI and asks the user to confirm every sign-in. See
[.NET MAUI applications](../guides/maui.md) and the tests in [ADR-006](../../adr/adr-006-app-sign-in.md).

## Sign in with a device code

Turn on the Device Code grant of a Native application, and sign in with `DeviceOAuth2Client`. See
[Sign-in with a code on another device](../guides/device-flow.md).

- For an access token of an API, add its `audience` with `AuthorizationParameters`, which this flow sends as well.
- This was not tested with Auth0: it follows Auth0's documentation ([ADR-014](../../adr/adr-014-device-flow.md)).

## Web applications

Register the callback URL as an allowed callback URL of a Regular Web Application, and follow the guide for
[ASP.NET Core](../guides/aspnetcore.md) or [ASP.NET (System.Web)](../guides/aspnet-system-web.md).

## Tokens and users

- Auth0 issues a refresh token when `Scopes` includes `offline_access` and the application is allowed it.
- When Auth0 returns `name` as JSON null, the user name falls back to `nickname`.

## Revoke a token

`RevokeTokenAsync` revokes a refresh token. Auth0 documents no revocation of an access token, which stays valid until it expires. See
[Revoke a token](../guides/results-and-errors.md#revoke-a-token).

- The tenant setting *Refresh Token Revocation Deletes Grant* decides whether the other refresh tokens of the same user, application and
  audience end as well.
- A Native or single-page application sends no client secret. Set its authentication method to None.
- This was not tested with Auth0: it follows Auth0's documentation ([ADR-015](../../adr/adr-015-token-revocation.md)).

## In the browser

Register a Single Page Application with the callback page of `Polhem.OAuth2.Wasm`, such as
`https://app.example.com/_content/Polhem.OAuth2.Wasm/callback.html`, as an allowed callback URL, and its origin as an allowed web origin. Auth0's documentation lets a single-page
application exchange the code with PKCE and without the client secret; this was not tested. See
[.NET in the browser](../guides/browser.md).

## Applications with a back end

An application with a back end of its own has the back end sign in: a web front end through the web sign-in, and a desktop or
mobile application through the back-end relay. See [Applications with a back end](../guides/separate-back-end.md).
