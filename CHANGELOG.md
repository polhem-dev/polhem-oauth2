# Changelog

**English** | [繁體中文](CHANGELOG.zh-TW.md)

Notable changes to Polhem.OAuth2, Polhem.OAuth2.AspNet, Polhem.OAuth2.AspNetCore and Polhem.OAuth2.Wasm, a few lines per
version. Each version links to its release notes under [`docs/en/changelogs/`](docs/en/changelogs/), which describe every
change in full and, for each breaking change, who it affects and how to migrate. Breaking changes are marked **Breaking:** here.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

> **1.x minor versions may contain breaking changes**, marked **Breaking:** here and described with their migration
> steps in the version's release notes. Patch versions do not. Versions follow [Semantic Versioning](https://semver.org/)
> from 2.0.0. Reference the packages with a range that stays within one minor version, for example `[1.4,1.5)`, rather
> than `1.*`. The policy and its reasons are in [ADR-010](docs/adr/adr-010-breaking-changes-in-1-x-minors.md).

## [1.11.0] - 2027-01-01

Details: [docs/en/changelogs/1.11.0.md](docs/en/changelogs/1.11.0.md)

- `IOAuth2ClientSource` supplies the clients of an ASP.NET Core application while it runs, for example from a database, so a provider can be added, changed or removed without a restart (ADR-018).
- A sign-in whose client got another client ID, endpoint or issuer after it started fails before the code is sent, also for the clients of `AddOAuth2Client`.
- `UserInfo.Issuer` and `UserInfo.IdTokenClaimsJson` return the checked issuer and the claims of the ID token, also through the back-end relay.
- `OidcOAuth2Options.RequireIdToken` fails a sign-in without an ID token.

## [1.10.0] - 2027-01-01

Details and migration steps: [docs/en/changelogs/1.10.0.md](docs/en/changelogs/1.10.0.md)

- The clients of `OidcOAuth2Options` and `OAuth2Options` compare the `iss` parameter of the redirect (RFC 9207) with `Issuer`, so a malicious provider cannot obtain the code of another one (ADR-017).
- `OAuth2Options.Issuer` is new, and `RequireCallbackIssuer` on both types also refuses a redirect without `iss`.
- The ASP.NET Core guide and sample show how to keep the user signed in with a cookie, protect a page and sign out, and the README says when to use this library.
- **Breaking:** A sign-in with `OidcOAuth2Options` fails when `Issuer` is not exactly what the provider sends, or when the discovery document announces `iss` and the redirect has none.
- **Breaking:** An application that creates `AuthorizationCallback` itself must pass `iss` when its provider announces it.
- **Breaking:** `FromDiscoveryAsync` refuses a discovery document whose `authorization_response_iss_parameter_supported` is not `true` or `false`.

## [1.9.0] - 2026-12-29

Details: [docs/en/changelogs/1.9.0.md](docs/en/changelogs/1.9.0.md)

- `DeviceOAuth2Client` signs in with a code that the user enters on another device (RFC 8628), for a terminal without a browser, a remote host or a television (ADR-014).
- `DeviceAuthorizationEndpoint` in the options holds the endpoint of that sign-in; it is set for Google, Microsoft Entra ID, Auth0, Okta and GitHub, and read from an OpenID Connect discovery document.
- `RevokeTokenAsync` on every client that returns tokens revokes a token at the provider (RFC 7009); with Google, that removes the user's grant to the whole project (ADR-015).
- `RevocationEndpoint` in the options holds its endpoint; it is set for Google, LINE, Sign in with Apple, Auth0 and Okta, and read from an OpenID Connect discovery document.
- `TokenSession` keeps a user signed in: it refreshes the tokens in time, stores them through an `ITokenStore` of the application, and tells a lost connection from a sign-in that has ended (ADR-016).
- `TokenSessionHandler` sends the access token of a session with the requests of an `HttpClient`, only to the origins that the application names.

## [1.8.0] - 2026-12-28

Details and migration steps: [docs/en/changelogs/1.8.0.md](docs/en/changelogs/1.8.0.md)

- `OAuth2Options` signs in with any OAuth2 provider that has no OpenID Connect, such as Bitbucket Cloud, with a function that maps its user (ADR-013).
- **Breaking:** The abstract base of every options type is renamed from `OAuth2Options` to `OAuth2OptionsBase`; recompile, and upgrade the core and web packages together.
- Polhem.OAuth2.Wasm: after the browser failed to load the package's `popup.js`, the next sign-in works without reloading the page, and the popup of the failed one closes.

## [1.7.1] - 2026-12-23

Details: [docs/en/changelogs/1.7.1.md](docs/en/changelogs/1.7.1.md)

- The documentation is a website, <https://docs.polhem.dev/polhem-oauth2/>, with search and an API reference. The README of the packages links to it.
- The code of the packages is the same as in 1.7.0.

## [1.7.0] - 2026-12-13

Details and migration steps: [docs/en/changelogs/1.7.0.md](docs/en/changelogs/1.7.0.md)

- New package Polhem.OAuth2.Wasm: .NET on WebAssembly in the browser, such as Avalonia.Browser and Blazor WebAssembly, signs in through a popup without a back end (ADR-012).
- `AppOAuth2Client.AuthorizeImplicitAsync` gets an access token with the implicit grant, for Google in the browser.
- Polhem.OAuth2 runs on WebAssembly in the browser, and its netstandard2.0 build references System.Text.Json 10.0.16 for CVE-2026-128145.

## [1.6.0] - 2026-12-08

Details and migration steps: [docs/en/changelogs/1.6.0.md](docs/en/changelogs/1.6.0.md)

- `OAuth2Options.AuthorizationParameters` adds parameters to the authorization request, such as `access_type=offline` for a Google refresh token; names the library sets are refused.
- `LoopbackOAuth2Client.AuthorizeAsync` and `AppOAuth2Client.AuthorizeAsync` return the tokens without reading the user, for an application that only calls an API.
- `CallbackParameters` on the results holds the redirect's other parameters, such as `picked_file_ids` of Google's picker for desktop applications.

## [1.5.0] - 2026-11-05

Details and migration steps: [docs/en/changelogs/1.5.0.md](docs/en/changelogs/1.5.0.md)

- When an application has a back end, the back end signs in, desktop applications included (ADR-011).
- `LoopbackRelayClient` signs a desktop or console application in through the back-end relay of its own ASP.NET Core back end.
- The ASP.NET Core relay accepts loopback application redirect URIs of `127.0.0.1` and `[::1]`, on any port when registered without one.
- **Breaking:** `OAuth2Client.GetUserInfoAsync(accessToken)` and `OAuth2Options.AcceptedClientIds` are removed; the back end signs in instead.

## [1.4.0] - 2026-10-21

Details and migration steps: [docs/en/changelogs/1.4.0.md](docs/en/changelogs/1.4.0.md)

- `GitHubOAuth2Options` signs in with GitHub, through a GitHub App or an OAuth App.
- `OAuth2Client.GetUserInfoAsync(accessToken)` returns the user of an access token from a front end, after the provider confirms which client it was issued to.
- `OidcOAuth2Options` signs in with any other OpenID Connect provider, with endpoints set by hand or read from its discovery document.
- `AppleOAuth2Options` signs a web application in with Apple, and the web managers accept the form POST callback it returns with.
- **Breaking:** Google, Auth0, Okta and Microsoft Entra ID check the ID token of a sign-in against the client and the user information.
- **Breaking:** An OpenID Connect provider leaves `UserInfo.Email` null when its `email_verified` claim is false.
- Requests to providers name the library in `User-Agent` and ask the token endpoint for JSON, and a token error sent with status 200 carries the provider's error code.

## [1.3.0] - 2026-09-26

Details and migration steps: [docs/en/changelogs/1.3.0.md](docs/en/changelogs/1.3.0.md)

- **Breaking:** A token response that names a token type other than `Bearer` fails the sign-in or the refresh.
- **Breaking:** The shared `HttpClient` that a client uses when none is passed in no longer follows redirects.
- Polhem.OAuth2 has a net8.0 build, whose default `HttpClient` replaces pooled connections and follows DNS changes, as on .NET 10.
- `OAuth2Options.ClientAuthentication` can send the client secret in an HTTP Basic header.
- `AddOAuth2AppRelay` reads its settings from a configuration section, and the ASP.NET Core `OAuth2Manager` can be derived from.
- Reading a response body now honors cancellation, and several sign-in failures of the web packages and the loopback client are fixed.

## [1.2.0] - 2026-09-25

Details and migration steps: [docs/en/changelogs/1.2.0.md](docs/en/changelogs/1.2.0.md)

- **Breaking:** The back-end relay protects its cache entries with data protection, so a code is not redeemed by a server of another version.
- **Breaking:** The relay refuses an application redirect URI that is no longer listed, and a `CodeLifetime` longer than 10 minutes.
- **Breaking:** A Facebook token endpoint error becomes an `OAuth2Exception` instead of an `HttpRequestException`.
- `OAuth2Client.Create(options, httpClientFactory)` and `AddOAuth2ClientWithHttpClientFactory` take each `HttpClient` from a factory, such as `IHttpClientFactory`.
- The relay can be started without exceptions and can return its URLs instead of redirecting, through `TryRedirectToAppAuthorization` and the `Create…Url` methods.
- The query of an authorization endpoint is kept, and `UserInfo.UserName` falls back to the given and family names for every OpenID Connect provider.

## [1.1.0] - 2026-09-19

Details and migration steps: [docs/en/changelogs/1.1.0.md](docs/en/changelogs/1.1.0.md)

- `AppOAuth2Client` signs in from .NET MAUI applications on Android, iOS and Mac Catalyst.
- The back-end relay of Polhem.OAuth2.AspNetCore lets an application sign in through its own back end, which keeps the provider's tokens.
- The net10.0 build of Polhem.OAuth2 is marked AOT compatible.
- The Microsoft Entra ID provider fills `UserName` for a personal Microsoft account.

## [1.0.0] - 2026-09-14

Details and migration steps: [docs/en/changelogs/1.0.0.md](docs/en/changelogs/1.0.0.md)

- **Breaking:** Bee.OAuth2 is renamed Polhem.OAuth2: package IDs, namespaces and target frameworks change, and the desktop packages are replaced by `LoopbackOAuth2Client`.
- **Breaking:** The provider classes and the state storage types are no longer public, and `AuthorizationResult` and `UserInfo` are sealed and read-only.
- **Breaking:** The web packages keep each sign-in in a protected cookie instead of session state, and their methods are renamed.
- **Breaking:** PKCE is on by default, options are checked when a client is created, endpoints must use https, and unexpected exceptions are thrown.
- **Breaking:** A JSON null field of the user information is `null`, and the Microsoft Entra ID user identifier is read from `sub`.
- `LoopbackOAuth2Client` signs in from desktop and console applications through the system browser, and every client returns its tokens and can refresh them.

[1.6.0]: https://github.com/polhem-dev/polhem-oauth2/releases/tag/v1.6.0
[1.5.0]: https://github.com/polhem-dev/polhem-oauth2/releases/tag/v1.5.0
[1.4.0]: https://github.com/polhem-dev/polhem-oauth2/releases/tag/v1.4.0
[1.3.0]: https://github.com/polhem-dev/polhem-oauth2/releases/tag/v1.3.0
[1.2.0]: https://github.com/polhem-dev/polhem-oauth2/releases/tag/v1.2.0
[1.1.0]: https://github.com/polhem-dev/polhem-oauth2/releases/tag/v1.1.0
[1.0.0]: https://github.com/polhem-dev/polhem-oauth2/releases/tag/v1.0.0
