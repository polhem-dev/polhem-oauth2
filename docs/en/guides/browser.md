# .NET in the browser

**English** | [繁體中文](../../zh-TW/guides/browser.md)

`Polhem.OAuth2.Wasm` signs in from .NET running on WebAssembly in the browser, such as an Avalonia.Browser or Blazor
WebAssembly application served as static files. The sign-in runs in a popup, and the provider redirects to a callback page
that the package ships ([ADR-012](../../adr/adr-012-browser-sign-in.md)).

## When to use something else

- **An application with a back end** lets the back end sign in, and the browser never holds the provider's tokens. See
  [Applications with a back end](separate-back-end.md).
- **Blazor WebAssembly with a standard OpenID Connect provider** is served by Microsoft's own packages,
  `Microsoft.AspNetCore.Components.WebAssembly.Authentication` and, for Microsoft Entra ID,
  `Microsoft.Authentication.WebAssembly.Msal`. They integrate with Blazor's authorization, which this package does not.

This package covers what those do not: other frameworks, such as Avalonia.Browser, providers without OpenID Connect, and
Google's access token.

It was tested with Avalonia.Browser and Blazor WebAssembly in Chrome on macOS. Other .NET frameworks on WebAssembly, and
Firefox and Safari, were not tested.

## Installing

```sh
dotnet add package Polhem.OAuth2.Wasm
```

The package targets `net10.0` and brings `Polhem.OAuth2` with it.

## Signing in

`BrowserPopup.AuthenticateAsync` is the function that `AppOAuth2Client` calls to open the sign-in, as `WebAuthenticator` is
in a [.NET MAUI application](maui.md):

```csharp
using Polhem.OAuth2;
using Polhem.OAuth2.Wasm;

var options = new AzureOAuth2Options
{
    ClientId = "your-client-id",
    RedirectUri = "https://app.example.com/_content/Polhem.OAuth2.Wasm/callback.html"
};
var client = new AppOAuth2Client(options, BrowserPopup.AuthenticateAsync);

// In the handler of the user's click:
AuthorizationResult result = await client.SignInAsync();
```

- Call `SignInAsync` in the handler of the user's click, with nothing awaited before it. A browser opens a popup only while
  it handles the click, and the call opens it before its first `await`. A popup that the browser blocks becomes a failed
  result with `PopupBlockedException`.
- Closing the popup becomes a failed result with `OperationCanceledException`, and an error from the provider, such as
  `access_denied`, one with `OAuth2Exception`.
- When the browser cannot load the package's `popup.js`, for example while it is offline, `SignInAsync` throws
  `JSException` instead of returning a failed result. Catch it, and let the user try again.
- Set no client secret: everything a page downloads is public. The client always uses PKCE.
- `AuthorizeAsync` returns the tokens without reading the user, for an application that only calls an API, and
  `RefreshTokenAsync` renews them where the provider issues a refresh token to the browser.
- The client returns the tokens and does not keep them. Where to keep them is the application's decision: memory is lost
  with the page, and `sessionStorage` and `localStorage` are readable by any script on the origin. A
  [`TokenSession`](keeping-users-signed-in.md#in-the-browser) without a store keeps them in memory and refreshes them.
- The user information stays in the browser. It is no proof of identity for a server.

## The callback page

The package ships `callback.html` as a static web asset, which Avalonia.Browser and Blazor WebAssembly serve at
`_content/Polhem.OAuth2.Wasm/callback.html` with no setup, in development and in the published `wwwroot`.

- Register `https://<your origin>/_content/Polhem.OAuth2.Wasm/callback.html` as the redirect URI, with the path under which
  the application is served, such as `https://example.github.io/app/_content/Polhem.OAuth2.Wasm/callback.html`. A provider
  that asks for the origin of a single-page application, such as Auth0's allowed web origins, gets `https://<your origin>`.
- The redirect URI must be `https`. `http` is refused, `localhost` included, so run the development server over https,
  such as with an `https` URL in `launchSettings.json`.
- The page passes its URL back to the application through `window.opener` and, in case a provider's
  `Cross-Origin-Opener-Policy` severs the opener, through a `BroadcastChannel`. Both stay on the application's origin, and
  the application accepts only a callback on the redirect URI with the state of its own request.
- If the server sends a `Content-Security-Policy`, allow the scripts of `_content/Polhem.OAuth2.Wasm/`, and allow the
  token and user information endpoints of the provider in `connect-src`.

## Providers

Only a provider that accepts a public client in the browser, and allows cross-origin requests to its token endpoint, can be
signed in to directly:

| Provider | In the browser |
|----------|----------------|
| [Google](../providers/google.md#in-the-browser) | An access token, without signing the user in: `AuthorizeImplicitAsync` (below) |
| [Microsoft Entra ID](../providers/microsoft-entra-id.md#in-the-browser) | Signs in, with the single-page application platform |
| [Auth0](../providers/auth0.md#in-the-browser), [Okta](../providers/okta.md#in-the-browser) | Single-page applications, by their documentation; not tested |
| [Other OpenID Connect providers](../providers/openid-connect.md#in-the-browser), [other OAuth2 providers](../providers/other-oauth2.md#in-the-browser) | When the provider allows it |
| Facebook, LINE, GitHub, Apple | Need a back end: their token endpoints require the client secret |

The measurements behind this table are in [ADR-012](../../adr/adr-012-browser-sign-in.md#test-results).

## Google: an access token without a back end

Google's Web application client refuses a code exchange without the client secret, so an application without a back end
gets an access token through the implicit grant instead:

```csharp
var options = new GoogleOAuth2Options
{
    ClientId = "your-client-id",
    RedirectUri = "https://app.example.com/_content/Polhem.OAuth2.Wasm/callback.html",
    Scopes = new[] { "https://www.googleapis.com/auth/drive.file" }
};
var client = new AppOAuth2Client(options, BrowserPopup.AuthenticateAsync);

TokenAuthorizationResult result = await client.AuthorizeImplicitAsync();
if (result.IsSuccess)
    Console.WriteLine($"Valid for {result.Token.ExpiresIn}");
```

- The access token arrives in the fragment of the redirect URI, and Google issues no refresh token. When it expires, after
  an hour, the user clicks again; Google asks for no consent again, though it may ask the user to choose an account.
- OAuth 2.1 drops the implicit grant. It is here because Google offers no other way for a browser application without a
  back end.
- `RevokeTokenAsync` can throw although Google [revoked the token](../providers/google.md#revoke-a-token): Google's documentation promises
  no cross-origin support for that endpoint.
- It only authorizes, and returns no user. A token issued to another application looks the same, so it proves nothing about
  who the user is.

## Trimming and AOT

`Polhem.OAuth2` and `Polhem.OAuth2.Wasm` are trim and AOT compatible, and a trimmed Avalonia.Browser publish showed no
warnings from them.

## Sample

The [OAuthBrowser](../../../samples/OAuthBrowser) sample is an Avalonia.Browser application that signs in to every provider
with a `Browser` section in its settings, and gets Google's access token. See [Samples](samples.md).
