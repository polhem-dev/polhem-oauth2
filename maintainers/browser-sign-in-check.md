# Manual check: sign-in from the browser

`Polhem.OAuth2.Wasm` drives a popup window of the browser through JavaScript, which the unit tests cannot run. The unit
tests cover the steps around the browser, in `PopupSignInTests`; this check covers the browser itself. Run it after changing
anything under `src/Polhem.OAuth2.Wasm/`, and before a release that changes the package.

The design and the reasons for it are in [ADR-012](../docs/adr/adr-012-browser-sign-in.md).

## What you need

- A provider that accepts a public client in the browser. Microsoft Entra ID works: register an application with the
  single-page application (SPA) platform, and add a redirect URI for each test application, of the form
  `https://localhost:<port>/_content/Polhem.OAuth2.Wasm/callback.html`. Delete the registration when you are done.
- Two test applications outside this repository, each with a project reference to `src/Polhem.OAuth2.Wasm`:
  - Blazor WebAssembly, from `dotnet new blazorwasm --empty`.
  - Avalonia.Browser, the `.Browser` project of `dotnet new avalonia.xplat`.
- A button in each that creates an `AppOAuth2Client` with `AzureOAuth2Options` and `BrowserPopup.AuthenticateAsync`, calls
  `SignInAsync` from its click handler before any `await`, and shows the result: the user, or the exception's type and
  message.
- https on localhost: the redirect URI must be https. `dotnet run` serves https with the ASP.NET Core development
  certificate. If the development server of the Avalonia.Browser template serves empty files, publish the application and
  serve its `wwwroot` over https with the exported development certificate instead.

## Steps

Run each step in Chrome, Firefox and Safari where you can, and note the browsers you used in the pull request.

| Step | Expected |
|------|----------|
| Click the button, and sign in in the popup. | The popup closes by itself, and the page shows the user. A refresh with the refresh token succeeds. |
| Click the button again while still signed in to the provider. | The same, without asking for a password if the provider remembers the user. |
| Click the button, and close the popup without signing in. | The page shows `OperationCanceledException` within about a second of closing. |
| Start the sign-in a few seconds after the click, for example after `await Task.Delay(6000)`. | The browser blocks the popup, and the page shows `PopupBlockedException`. |
| Open the browser's developer console during the steps above. | No errors from `popup.js`, `callback.js` or the .NET runtime. |

A run that hangs on "signing in" after the popup closed is a failure: the result must always reach the page.
