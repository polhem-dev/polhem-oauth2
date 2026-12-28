# ADR-012: Sign in from .NET running in the browser

**English** | [繁體中文](adr-012-browser-sign-in.zh-TW.md)

## Status

Accepted (2026-12-13). Implemented on 2026-12-13 in pull requests
[#66](https://github.com/polhem-dev/polhem-oauth2/pull/66),
[#68](https://github.com/polhem-dev/polhem-oauth2/pull/68) and
[#69](https://github.com/polhem-dev/polhem-oauth2/pull/69), and released in 1.7.0. "Test results" records the
measurements this decision rests on.

## Context

.NET applications that run in the browser on WebAssembly, such as Avalonia.Browser and Blazor WebAssembly applications, are
often served as static files with no back end of their own. The library signs in desktop, console and .NET MAUI
applications directly and web applications on the server, but offers nothing for a front end running in the browser.

Microsoft's authentication packages cover Blazor WebAssembly only
([standalone Blazor WebAssembly with the Authentication library](https://learn.microsoft.com/aspnet/core/blazor/security/webassembly/standalone-with-authentication-library?view=aspnetcore-10.0)):

- `Microsoft.AspNetCore.Components.WebAssembly.Authentication` (`AddOidcAuthentication`) works with an OpenID Connect
  provider, uses the authorization code flow with PKCE, and signs in with full-page redirects through the Blazor router.
- `Microsoft.Authentication.WebAssembly.Msal` (`AddMsalAuthentication`) is for Microsoft Entra ID, and signs in in a popup
  by default.
- Both are bound to Blazor's components and router, so an Avalonia.Browser application cannot use them, and neither serves a
  provider without OpenID Connect.

The browser differs from the platforms the library supports:

- There is no loopback listener and no system browser session, so the redirect lands on a page of the application's own origin.
- Nothing in the page is secret, so only a provider that accepts a public client in the browser, without a client secret,
  and allows cross-origin requests to its token endpoint can be signed in to directly.
- A full-page redirect reloads the .NET runtime and loses the application's state, so the sign-in runs in a popup.

## Decision

### Scope

- A new package, `Polhem.OAuth2.Wasm`, signs in from .NET on WebAssembly in the browser, for applications without a back end.
  An application with a back end lets the back end sign in (ADR-011).
- It is tested with Avalonia.Browser and Blazor WebAssembly. Other .NET frameworks on WebAssembly are not tested, and the
  documentation says so.
- For Blazor WebAssembly with a standard OpenID Connect provider, the documentation points to Microsoft's package first,
  which integrates with Blazor's authorization. `Polhem.OAuth2.Wasm` is for the cases it does not cover: other frameworks,
  providers without OpenID Connect, and Google's access token (below).

### Design

- The package carries a JavaScript module and a static callback page, so that `Polhem.OAuth2` stays free of JavaScript. The
  module is called through `[JSImport]` and `[JSExport]`, which do not depend on Blazor.
- It supplies the `authenticate` function of `AppOAuth2Client` (ADR-006): it opens the authorization URL in a popup and
  returns the URL the callback page received. The code exchange, PKCE, the state check and the user information stay in
  `AppOAuth2Client`, so the package adds no client class and accepts the same provider options, OAuth2 and OpenID Connect
  alike. `AppOAuth2Client` keeps refusing Sign in with Apple and GitHub.
- The popup opens synchronously in the user's click, before any `await`: a popup opened later is blocked (see "Test results").
  When the access token of a provider without a refresh token expires, the application asks the user to click again.
- The callback page hands its URL back through `window.opener.postMessage` and through a `BroadcastChannel` of the same
  origin, and the application takes the first. The opener survived the tested providers' pages, but a provider's
  `Cross-Origin-Opener-Policy` can sever it.
- The client returns the tokens and does not keep them, as on the other platforms. Where they are kept is the application's
  decision, because every place in the browser trades persistence against exposure to script.
  `TokenSession` (ADR-016) leaves that decision to the application as well: without a store it keeps the tokens in memory.

### Changes to `Polhem.OAuth2`

- In the browser, the shared `HttpClient` uses a handler that runs there, because `SocketsHttpHandler` does not.
- In the browser, requests carry no `User-Agent` header of the library. The tested providers accepted it from Chrome (see
  "Test results"), but it is not a CORS-safelisted header, so it makes every token request need a preflight, which a
  provider is not obliged to allow.

### Google: the token flow

Google's Web application client refuses a code exchange without the client secret, PKCE or not, while it accepts
`response_type=token`. The library therefore supports Google's flow for client-side web applications in the browser:

- The redirect's fragment carries the access token, and no refresh token. After it expires, the application asks again; while
  the user's grant stands, Google asks for no consent, though it may ask the user to choose an account.
- The authorization request carries no `nonce`, which Google refuses with this flow, and no `access_type=offline`, which has
  no use without a refresh token.
- The flow only authorizes: it returns the access token and does not sign the user in, because a token issued to another
  application looks the same. It is `AppOAuth2Client.AuthorizeImplicitAsync`, a method of its own rather than a Google
  setting, so that the call names the flow and the other clients need no check against it.
- OAuth 2.1 drops this flow, and the token travels in the URL fragment. The documentation states both.

## Out of scope

- Calling a provider's API, and Google's picker.
- Keeping or renewing tokens in the background. `TokenSession` renews them on request since 1.9.0 (ADR-016).
- An application with a back end: ADR-011.

## Consequences

- An Avalonia.Browser application without a back end, such as the web version of Polhem MD, can get a Google access token
  for Drive, and can sign in to Microsoft Entra ID.
- A browser application with Google asks the user to click again every hour, because Google issues no refresh token there.
- Providers that need the client secret for every code exchange cannot be signed in to from the browser, and the
  documentation lists them as needing a back end.

## Test results

Measured on 2026-12-13 in Chrome on macOS, with a throwaway static page served from `http://localhost:8765` that built the
authorization URL itself, opened it in a popup, and called the endpoints with `fetch`, without this library:

| Item | Google, Web application client | Microsoft Entra ID, single-page application platform |
|------|--------------------------------|------------------------------------------------------|
| Redirect URI | `http://localhost:8765/callback.html` | `http://localhost:8765/callback.html` |
| OpenID Connect discovery from the browser | Allowed | Allowed |
| Code exchange with PKCE and no client secret | Refused: `invalid_request`, "client_secret is missing." The response was readable, so the token endpoint allows cross-origin requests | Accepted: access token, refresh token and ID token |
| `response_type=token` | Accepted: access token, `expires_in` 3598, no refresh token. Refused with `nonce`: "Parameter not allowed for this message type: nonce" | Not tested |
| User information endpoint from the browser | Allowed | Allowed (`https://graph.microsoft.com/oidc/userinfo`) |
| API from the browser | Allowed (Drive `about`, `drive.file` scope) | Allowed (Graph `/me`) |
| Refresh without a client secret | — | Accepted |
| Token request with a `User-Agent` header | Not refused | Not refused |
| `window.opener` on the callback page | Present | Present |
| `popup.closed` before the callback ran | Never read true | Never read true |

- A popup opened 6 seconds after the click, outside the user's activation, was blocked: `window.open` returned null.
- Whether Chrome sent the `User-Agent` header, rather than dropping it, was not checked. Firefox and Safari were not tested.
- Entra ID's documentation gives a refresh token issued to a `spa` redirect URI a lifetime of 24 hours
  ([authorization code flow](https://learn.microsoft.com/entra/identity-platform/v2-oauth2-auth-code-flow)); that lifetime was
  not measured.

From the providers' documentation, not measured:

- Auth0 and Okta accept the code exchange with PKCE and no client secret from a single-page application. Their cross-origin
  settings (Auth0's allowed web origins, Okta's trusted origins) were not checked.
- GitHub requires the client secret for every code exchange, as ADR-006 measured, and does not support the implicit grant.
- Facebook requires the app secret for the code exchange and documents no PKCE, but offers `response_type=token`.
- LINE requires the client secret at its token endpoint even with PKCE, and supports only `response_type=code`.
- Sign in with Apple needs a client secret signed with a private key (ADR-009).
