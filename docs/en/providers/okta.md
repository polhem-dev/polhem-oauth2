# Okta

**English** | [繁體中文](../../zh-TW/providers/okta.md)

`OktaOAuth2Options` signs in with an Okta org through OpenID Connect. The provider name of its results is `Okta`.

## Options

- `Domain`, `ClientId` and `RedirectUri` are required. `Domain` is the host name of the org, with or without `https://`.
  The options shared by every provider are described in [Options](../guides/options.md).
- Okta uses the `default` authorization server unless `AuthorizationServerId` names another one; an empty value selects the
  org authorization server. Okta creates the `default` server only in an org of the Integrator Free Plan or with API Access
  Management, so another org sets the empty value.
- The authorization server needs an access policy with a rule that allows the authorization code grant. Without one, the
  sign-in fails with a policy evaluation error.
- Okta registers a web application for `client_secret_basic` unless told otherwise. Set `ClientAuthentication` to
  `ClientSecretBasic` for an application that refuses the secret in the request body; the web application of an Okta org
  tested on 2026-09-26 accepted both methods.

## Desktop and console applications

| Application type | Redirect URI | Port |
|------------------|--------------|------|
| Native, with client authentication None and PKCE required | `http://localhost:53682/callback` | Must match |

This registration was tested on 2026-09-14, and the code was exchanged without the client secret
([ADR-004](../../adr/adr-004-system-browser-loopback.md)).

## .NET MAUI applications

Register a custom scheme as a sign-in redirect URI of a Native application; it signed in on iOS, Mac Catalyst and Android.
See [.NET MAUI applications](../guides/maui.md) and the tests in [ADR-006](../../adr/adr-006-app-sign-in.md).

## Sign in with a device code

Allow the Device Authorization grant in a Native application and in a rule of the authorization server's access policy, and sign in
with `DeviceOAuth2Client`. See
[Sign-in with a code on another device](../guides/device-flow.md).

This was not tested with Okta: it follows Okta's documentation ([ADR-014](../../adr/adr-014-device-flow.md)).

## Web applications

Register the callback URL as a sign-in redirect URI of a Web application, and follow the guide for
[ASP.NET Core](../guides/aspnetcore.md) or [ASP.NET (System.Web)](../guides/aspnet-system-web.md).

## Tokens and users

Okta issues a refresh token when `Scopes` includes `offline_access` and the application is allowed the Refresh Token grant.

## Revoke a token

`RevokeTokenAsync` revokes a refresh token together with its access token, or an access token alone. See
[Revoke a token](../guides/results-and-errors.md#revoke-a-token).

This was not tested with Okta: it follows Okta's documentation ([ADR-015](../../adr/adr-015-token-revocation.md)).

## In the browser

Register a Single-Page Application with the callback page of `Polhem.OAuth2.Wasm`, such as
`https://app.example.com/_content/Polhem.OAuth2.Wasm/callback.html`, as a sign-in redirect URI, and its origin as a trusted origin for CORS. Okta's documentation lets a single-page
application exchange the code with PKCE and without the client secret; this was not tested. See
[.NET in the browser](../guides/browser.md).

## Applications with a back end

An application with a back end of its own has the back end sign in: a web front end through the web sign-in, and a desktop or
mobile application through the back-end relay. See [Applications with a back end](../guides/separate-back-end.md).
