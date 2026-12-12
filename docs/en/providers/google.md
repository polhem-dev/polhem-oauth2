# Google

**English** | [繁體中文](../../zh-TW/providers/google.md)

`GoogleOAuth2Options` signs in with a Google account through OpenID Connect. The provider name of its results is `Google`.
Google registers desktop, web, iOS and Android clients separately, each as an OAuth client of its own type in the Google
Cloud console.

## Options

- `ClientId` and `RedirectUri` are required, and `ClientSecret` is set for desktop and web clients. The options shared by every
  provider are described in [Options](../guides/options.md).
- The library checks the ID token of each sign-in: it must be issued to `ClientId` by `https://accounts.google.com` or
  `accounts.google.com`, and name the same user as the user information ([ADR-008](../../adr/adr-008-generic-openid-connect-provider.md)).

## Desktop and console applications

| Application type | Redirect URI | Port |
|------------------|--------------|------|
| Desktop app | `http://127.0.0.1:0/callback` | Any port was accepted |

- This registration was tested on 2026-09-14 ([ADR-004](../../adr/adr-004-system-browser-loopback.md)).
- The tested client had its redirect URIs registered. Google's documentation differs on whether a desktop app needs
  them, and lists the client secret as optional for installed applications.
- `LoopbackOAuth2Client` sends the client secret to Google, because Google's token endpoint refused the code of a Desktop app
  client without it in the test of 2026-09-26. For the same reason a desktop application uses `GoogleOAuth2Options`, not
  [`OidcOAuth2Options`](openid-connect.md), which sends no secret from a desktop application.

## .NET MAUI applications

- iOS and Mac Catalyst sign in directly with an iOS client that names the bundle ID. The redirect URI is
  `com.googleusercontent.apps.<client id>:/oauthredirect`, or a custom scheme equal to the bundle ID, and no client secret is
  needed: Google decides by the client type.
- Android signs in through the back end. An Android client refuses a custom scheme redirect ("Custom URI scheme is not enabled
  for your Android client"), and Google's [guide for native applications](https://developers.google.com/identity/protocols/oauth2/native-app)
  no longer offers a loopback redirect to Android clients, so a redirect cannot return to the application.
- An Android application without a back end can still call Google APIs, outside this library. Google Identity Services'
  `AuthorizationClient`, in the `play-services-auth` library and bound for .NET as `Xamarin.GooglePlayServices.Auth`, returns
  an access token for the requested scopes on the device ([Authorize access to user data](https://developer.android.com/identity/authorization)).
  It returns no refresh token: the application asks again when the token expires, which shows nothing while the user's
  grant stands. Polhem MD calls Google Drive this way on Android
  ([polhem-dev/polhem-md#251](https://github.com/polhem-dev/polhem-md/issues/251)).

See [.NET MAUI applications](../guides/maui.md) and the tests in [ADR-006](../../adr/adr-006-app-sign-in.md).

## Web applications

Register an OAuth client of the Web application type with the callback URL as its redirect URI, and follow the guide for
[ASP.NET Core](../guides/aspnetcore.md) or [ASP.NET (System.Web)](../guides/aspnet-system-web.md). A web application can also
sign in to Google with [`OidcOAuth2Options`](openid-connect.md) read from `https://accounts.google.com`.

## Tokens and users

- Google returns a refresh token only when the authorization request asks for one with `access_type=offline`. In the test of
  2026-12-08 ([polhem-dev/polhem-md#157](https://github.com/polhem-dev/polhem-md/issues/157)), a Desktop app client got
  none without it. Add the parameter with `AuthorizationParameters`; Google returns the refresh token on the first consent,
  so a web application also adds `prompt=consent` to get one again:

  ```csharp
  options.AuthorizationParameters["access_type"] = "offline";
  ```

- The refresh request of a Desktop app client must carry the client secret as well, which `LoopbackOAuth2Client.RefreshTokenAsync`
  sends.
- `UserId` is the `sub` claim, a number written as a string.

## Google APIs without signing the user in

An application that calls a Google API, such as Drive, and needs no identity uses `AuthorizeAsync` instead of
`SignInAsync`. It returns the tokens and reads no user: there is no user information request and no ID token check, so the
scopes need not include `openid`, `email` or `profile`.

Google's file picker for desktop applications is an example. It runs in the same authorization request, after the consent
screen, and accepts the `https://www.googleapis.com/auth/drive.file` scope only on its own. The redirect carries the chosen
files in `picked_file_ids`, as comma-separated IDs, which the result returns in `CallbackParameters`:

```csharp
var options = new GoogleOAuth2Options
{
    ClientId = "your-client-id",
    ClientSecret = "your-client-secret",
    RedirectUri = "http://127.0.0.1:0/callback",
    Scopes = new[] { "https://www.googleapis.com/auth/drive.file" }
};
options.AuthorizationParameters["access_type"] = "offline";
options.AuthorizationParameters["prompt"] = "consent";
options.AuthorizationParameters["trigger_onepick"] = "true";
options.AuthorizationParameters["allow_multiple"] = "true";
options.AuthorizationParameters["allow_folder_selection"] = "true";
options.AuthorizationParameters["mimetypes"] = "text/markdown";

var client = new LoopbackOAuth2Client(options);
TokenAuthorizationResult result = await client.AuthorizeAsync();

if (result.IsSuccess && result.CallbackParameters.TryGetValue("picked_file_ids", out string? ids))
    Console.WriteLine($"Picked {ids}; refresh token: {result.Token.RefreshToken is not null}");
```

- `trigger_onepick=true` shows the picker, and Google requires `prompt=consent` with it. `allow_multiple`,
  `allow_folder_selection` and `mimetypes` are optional.
- These parameters and the scope rule were measured on 2026-12-08 with a Desktop app client
  ([polhem-dev/polhem-md#157](https://github.com/polhem-dev/polhem-md/issues/157)).
- A parameter that the library sets itself, such as `state`, `redirect_uri` or `code_challenge`, cannot be set this way:
  the client refuses it when it is created.

## Applications with a back end

An application with a back end of its own has the back end sign in: a web front end through the web sign-in, and a desktop or
mobile application through the back-end relay. See [Applications with a back end](../guides/separate-back-end.md).
