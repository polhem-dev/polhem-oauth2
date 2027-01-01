# Polhem.OAuth2

**English** | [繁體中文](https://github.com/polhem-dev/polhem-oauth2/blob/main/README.zh-TW.md)

[![Build CI](https://github.com/polhem-dev/polhem-oauth2/actions/workflows/build-ci.yml/badge.svg)](https://github.com/polhem-dev/polhem-oauth2/actions/workflows/build-ci.yml)
[![Quality Gate Status](https://sonarcloud.io/api/project_badges/measure?project=polhem-dev_polhem-oauth2&metric=alert_status)](https://sonarcloud.io/project/overview?id=polhem-dev_polhem-oauth2)
[![Bugs](https://sonarcloud.io/api/project_badges/measure?project=polhem-dev_polhem-oauth2&metric=bugs)](https://sonarcloud.io/project/overview?id=polhem-dev_polhem-oauth2)
[![Vulnerabilities](https://sonarcloud.io/api/project_badges/measure?project=polhem-dev_polhem-oauth2&metric=vulnerabilities)](https://sonarcloud.io/project/overview?id=polhem-dev_polhem-oauth2)
[![Code Smells](https://sonarcloud.io/api/project_badges/measure?project=polhem-dev_polhem-oauth2&metric=code_smells)](https://sonarcloud.io/project/overview?id=polhem-dev_polhem-oauth2)
[![Coverage](https://sonarcloud.io/api/project_badges/measure?project=polhem-dev_polhem-oauth2&metric=coverage)](https://sonarcloud.io/project/overview?id=polhem-dev_polhem-oauth2)

Lightweight sign-in for .NET with OAuth2 and OpenID Connect (OIDC). Desktop and console applications sign in through the system
browser with a loopback redirect and PKCE, directly or through their own back end, on Windows, macOS and Linux. .NET MAUI applications on Android, iOS and Mac
Catalyst sign in through `WebAuthenticator`, directly or through their own back end. .NET applications on WebAssembly in the
browser, such as Avalonia.Browser and Blazor WebAssembly, sign in through a popup. ASP.NET Core and ASP.NET (System.Web)
applications use the authorization code flow with PKCE, and keep each sign-in in a protected cookie. A terminal without a browser
signs in with a [code that the user enters on another device](https://github.com/polhem-dev/polhem-oauth2/blob/main/docs/en/guides/device-flow.md).

The documentation is at <https://docs.polhem.dev/polhem-oauth2/>.

## Supported accounts

Every account signs in with the OAuth2 authorization code flow, except Google in the browser, which gets an access token with the implicit grant, and a sign-in with a device code. "OAuth2 + OIDC" means the account also returns an
OIDC ID token, which the library checks or reads the user from; "OAuth2" means the user comes from the provider's own API.

| Account | Protocol | Desktop and console | .NET MAUI | Browser (WebAssembly) | ASP.NET Core and System.Web |
|---------|----------|---------------------|-----------|-----------------------|-----------------------------|
| [Google](https://github.com/polhem-dev/polhem-oauth2/blob/main/docs/en/providers/google.md) | OAuth2 + OIDC | Directly or through the back end | Directly on iOS and Mac Catalyst; through the back end on Android | An access token, without signing the user in | Yes |
| [Facebook](https://github.com/polhem-dev/polhem-oauth2/blob/main/docs/en/providers/facebook.md) | OAuth2 | Directly or through the back end | Directly or through the back end | Only with a back end | Yes |
| [LINE](https://github.com/polhem-dev/polhem-oauth2/blob/main/docs/en/providers/line.md) | OAuth2, with the email address from the OIDC ID token | Directly or through the back end | Directly on iOS and Mac Catalyst; through the back end on Android | Only with a back end | Yes |
| [Microsoft Entra ID](https://github.com/polhem-dev/polhem-oauth2/blob/main/docs/en/providers/microsoft-entra-id.md) | OAuth2 + OIDC | Directly or through the back end | Directly or through the back end | Directly | Yes |
| [Auth0](https://github.com/polhem-dev/polhem-oauth2/blob/main/docs/en/providers/auth0.md) | OAuth2 + OIDC | Directly or through the back end | Directly or through the back end | Directly, not tested | Yes |
| [Okta](https://github.com/polhem-dev/polhem-oauth2/blob/main/docs/en/providers/okta.md) | OAuth2 + OIDC | Directly or through the back end | Directly or through the back end | Directly, not tested | Yes |
| [GitHub](https://github.com/polhem-dev/polhem-oauth2/blob/main/docs/en/providers/github.md) | OAuth2 | Directly or through the back end | Through the back end only | Only with a back end | Yes |
| [Apple](https://github.com/polhem-dev/polhem-oauth2/blob/main/docs/en/providers/apple.md) | OAuth2 + OIDC | Through the back end only | Through the back end only | Only with a back end | Yes |
| [Any other OIDC provider](https://github.com/polhem-dev/polhem-oauth2/blob/main/docs/en/providers/openid-connect.md), such as Keycloak or GitLab | OAuth2 + OIDC | Directly when the provider accepts a public client, or through the back end | Directly or through the back end | Directly when the provider allows it | Yes |
| [Any other OAuth2 provider](https://github.com/polhem-dev/polhem-oauth2/blob/main/docs/en/providers/other-oauth2.md), such as Bitbucket Cloud | OAuth2 | Directly when the provider allows it, or through the back end | Directly when the provider allows it, or through the back end | Directly when the provider allows it | Yes |

"Through the back end" means that the application signs in through its own ASP.NET Core back end, which an application
with a back end always does: see
[Applications with a back end](https://github.com/polhem-dev/polhem-oauth2/blob/main/docs/en/guides/separate-back-end.md). Each account's
document says what to register with the provider and what it was tested with.

## When to use this library

It fits when:

- the same sign-in has to work in several kinds of application, such as a website, a desktop application and a mobile application;
- users sign in with providers that differ, such as LINE or GitHub next to any OpenID Connect provider;
- mobile and desktop applications sign in through your own back end.

Look at another library first in these cases:

| Your situation | Look at |
|----------------|---------|
| Only an ASP.NET Core website, with sign-in that is part of its authentication and authorization | ASP.NET Core itself: [OpenID Connect](https://learn.microsoft.com/aspnet/core/security/authentication/configure-oidc-web-authentication) and [external providers](https://learn.microsoft.com/aspnet/core/security/authentication/social/social-without-identity) |
| Only Microsoft Entra ID, with a broker such as Windows Web Account Manager, or with claims challenges | [MSAL.NET](https://learn.microsoft.com/entra/msal/dotnet/) |
| A native application that signs in only with OpenID Connect providers, or that needs DPoP | [Duende.IdentityModel.OidcClient](https://docs.duendesoftware.com/identitymodel-oidcclient/) |
| An authorization server of your own, or an API that validates the tokens it receives | [OpenIddict](https://documentation.openiddict.com/) |

## Packages

| Package | Target frameworks | Use it for |
|---------|-------------------|------------|
| [Polhem.OAuth2](https://www.nuget.org/packages/Polhem.OAuth2) | netstandard2.0, net8.0, net10.0 | The providers, sign-in from desktop, console and .NET MAUI applications, and other server frameworks |
| [Polhem.OAuth2.AspNetCore](https://www.nuget.org/packages/Polhem.OAuth2.AspNetCore) | net10.0 | ASP.NET Core applications |
| [Polhem.OAuth2.AspNet](https://www.nuget.org/packages/Polhem.OAuth2.AspNet) | net472 | ASP.NET Web Forms and MVC applications on System.Web |
| [Polhem.OAuth2.Wasm](https://www.nuget.org/packages/Polhem.OAuth2.Wasm) | net10.0 | .NET applications on WebAssembly in the browser |

```sh
dotnet add package Polhem.OAuth2
```

The web and browser packages depend on Polhem.OAuth2, so an application adds only its own package, such as
`dotnet add package Polhem.OAuth2.AspNetCore`.

1.x minor versions may contain breaking changes, which the [changelog](https://github.com/polhem-dev/polhem-oauth2/blob/main/CHANGELOG.md)
marks. Reference the packages with a range that stays within one minor version, for example `[1.4,1.5)`, rather than `1.*`
([ADR-010](https://github.com/polhem-dev/polhem-oauth2/blob/main/docs/adr/adr-010-breaking-changes-in-1-x-minors.md)).

## Getting started with Google

### OAuth2 in a desktop application

`LoopbackOAuth2Client` listens on the redirect URI, opens the sign-in in the default browser, and exchanges the code
when Google redirects back. Create an OAuth client of the Desktop app type in the Google Cloud console.

```csharp
using Polhem.OAuth2;

var options = new GoogleOAuth2Options
{
    ClientId = "your-client-id",
    ClientSecret = "your-client-secret",
    RedirectUri = "http://127.0.0.1:0/callback"
};

var client = new LoopbackOAuth2Client(options);
AuthorizationResult result = await client.SignInAsync();

if (result.IsSuccess)
    Console.WriteLine($"{result.UserInfo.UserId} {result.UserInfo.UserName} {result.UserInfo.Email}");
else
    Console.WriteLine($"The sign-in failed: {result.Exception.Message}");
```

An application that only calls a Google API, such as Drive, uses `AuthorizeAsync`, which returns the tokens without reading
the user, and adds parameters such as `access_type=offline` with `AuthorizationParameters`. The
[Google](https://github.com/polhem-dev/polhem-oauth2/blob/main/docs/en/providers/google.md#google-apis-without-signing-the-user-in)
document shows it with Google's file picker for desktop applications.

### An access token in the browser

An application on WebAssembly in the browser without a back end adds `Polhem.OAuth2.Wasm` and gets an access token for a
Google API through a popup. Google offers no sign-in without a client secret there, so the application gets no user.
Create an OAuth client of the Web application type, and register the package's callback page as its redirect URI.

```csharp
using Polhem.OAuth2;
using Polhem.OAuth2.Wasm;

var options = new GoogleOAuth2Options
{
    ClientId = "your-client-id",
    RedirectUri = "https://app.example.com/_content/Polhem.OAuth2.Wasm/callback.html",
    Scopes = new[] { "https://www.googleapis.com/auth/drive.file" }
};
var client = new AppOAuth2Client(options, BrowserPopup.AuthenticateAsync);

// In the handler of the user's click, before anything that awaits:
TokenAuthorizationResult result = await client.AuthorizeImplicitAsync();
```

Providers that accept a public client in the browser, such as Microsoft Entra ID, sign the user in with `SignInAsync`
instead. See [.NET in the browser](https://github.com/polhem-dev/polhem-oauth2/blob/main/docs/en/guides/browser.md).

### OAuth2 in ASP.NET Core

Create an OAuth client of the Web application type, and register the callback URL as its redirect URI.

```csharp
using Polhem.OAuth2;

builder.Services.AddControllers();
builder.Services.AddOAuth2Client("Google", new GoogleOAuth2Options
{
    ClientId = "your-client-id",
    ClientSecret = "your-client-secret",
    RedirectUri = "https://localhost:7032/auth/callback"
});

var app = builder.Build();
app.MapControllers();
```

```csharp
using Microsoft.AspNetCore.Mvc;
using Polhem.OAuth2;
using Polhem.OAuth2.AspNetCore;

public class AuthController(OAuth2Manager oauth2Manager) : ControllerBase
{
    [HttpGet("/auth/login")]
    public IActionResult Login()
    {
        return Redirect(oauth2Manager.CreateAuthorizationUrl(HttpContext, "Google"));
    }

    [HttpGet("/auth/callback")]
    public async Task<IActionResult> Callback()
    {
        AuthorizationResult result = await oauth2Manager.CompleteAuthorizationAsync(HttpContext, HttpContext.RequestAborted);
        return result.IsSuccess
            ? Content($"{result.UserInfo.UserId} {result.UserInfo.UserName} {result.UserInfo.Email}")
            : Content($"The sign-in failed: {result.Exception.Message}");
    }
}
```

### OpenID Connect in a web application

`OidcOAuth2Options.FromDiscoveryAsync` reads the endpoints from the provider's discovery document. Call it once, when the
application starts:

```csharp
var keycloak = await OidcOAuth2Options.FromDiscoveryAsync("https://sso.example.com/realms/example");
keycloak.ProviderName = "Keycloak";
keycloak.ClientId = "your-client-id";
keycloak.ClientSecret = "your-client-secret";
keycloak.RedirectUri = "https://localhost:7032/auth/callback";
builder.Services.AddOAuth2Client("Keycloak", keycloak);
```

The controller above works unchanged. For another OpenID Connect provider, such as GitLab or AWS Cognito, pass that
provider's address instead, and give it a `ProviderName` of its own. A provider that has options of its own, such as
Google, signs in with those options instead.

## More documentation

The [documentation index](https://github.com/polhem-dev/polhem-oauth2/blob/main/docs/en/README.md) lists a guide for each
kind of application, a document for each account, and the topics they share, such as the options, the results and errors,
and [migrating from Bee.OAuth2](https://github.com/polhem-dev/polhem-oauth2/blob/main/docs/en/guides/migrating-from-bee-oauth2.md).
The [samples](https://github.com/polhem-dev/polhem-oauth2/blob/main/docs/en/guides/samples.md) are applications you can run.

## Design decisions

The reasons behind the design are recorded in the
[architecture decision records](https://github.com/polhem-dev/polhem-oauth2/blob/main/docs/adr/README.md).

## License

[MIT](https://github.com/polhem-dev/polhem-oauth2/blob/main/LICENSE.txt). Copyright (c) Polhem contributors.

Polhem.OAuth2 continues [Bee.OAuth2](https://github.com/jeff377/bee-oauth2).
