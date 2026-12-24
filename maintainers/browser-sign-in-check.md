# Manual check: sign-in from the browser

`Polhem.OAuth2.Wasm` drives a popup window of the browser through JavaScript, which the unit tests cannot run. The unit
tests cover the steps around the browser, in `PopupSignInTests`.

The browser tests in `tests/Polhem.OAuth2.BrowserTests` run in CI, in the `browser-tests` job of `build-ci.yml`, in
Chromium, Firefox and WebKit through Playwright. They sign in to `tests/Polhem.OAuth2.FakeProvider` from another origin
and cover: signing in and refreshing, a provider that declines, closing the popup on the provider's page, a popup that
`window.open` refuses, signing in again after `popup.js` failed to load, the implicit grant, and no errors in the
console. Run them locally with
`tests/Polhem.OAuth2.BrowserTests/run-browser-tests.sh`.

This check covers what they cannot: a real provider, the browsers that users run, and the browser's own popup blocker,
which Playwright keeps from blocking. Run it after changing anything under `src/Polhem.OAuth2.Wasm/` that changes how the
popup opens, navigates or closes, and before a release that changes the package.

The design and the reasons for it are in [ADR-012](../docs/adr/adr-012-browser-sign-in.md).

## What you need

- A provider that accepts a public client in the browser. Microsoft Entra ID works: register an application with the
  single-page application (SPA) platform, and add a redirect URI for each test application, of the form
  `https://localhost:<port>/_content/Polhem.OAuth2.Wasm/callback.html`. Delete the registration when you are done.
- Two test applications:
  - Avalonia.Browser: the [OAuthBrowser](../samples/OAuthBrowser) sample, with the registration in the `Browser` section of
    `Providers.Azure` in `OAuthConfig.json` ([Samples](../docs/en/guides/samples.md#settings)).
  - Blazor WebAssembly, outside this repository, from `dotnet new blazorwasm --empty` with a project reference to
    `src/Polhem.OAuth2.Wasm`. Add a button that creates an `AppOAuth2Client` with `AzureOAuth2Options` and
    `BrowserPopup.AuthenticateAsync`, calls `SignInAsync` from its click handler before any `await`, and shows the result:
    the user, or the exception's type and message.
- https on localhost: the redirect URI must be https. `dotnet run` serves both applications over https with the ASP.NET Core
  development certificate.

## Steps

Run each step in Chrome, Firefox and Safari where you can, and note the browsers you used in the pull request.

| Step | Expected |
|------|----------|
| Click the button, and sign in in the popup. | The popup closes by itself, and the page shows the user. A refresh with the refresh token succeeds. |
| Click the button again while still signed in to the provider. | The same, without asking for a password if the provider remembers the user. |
| Click the button, and close the popup on the provider's sign-in page. | The page shows `OperationCanceledException` within about a second of closing. A provider page that sets `Cross-Origin-Opener-Policy` could make the popup look closed earlier. |
| Start the sign-in a few seconds after the click, for example after `await Task.Delay(6000)`. | The browser blocks the popup, and the page shows `PopupBlockedException`. |

A run that hangs on "signing in" after the popup closed is a failure: the result must always reach the page.
