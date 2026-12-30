# Samples

**English** | [繁體中文](../../zh-TW/guides/samples.md)

| Sample | Shows |
|--------|-------|
| [OAuthConsole](../../../samples/OAuthConsole) | Desktop sign-in from a console application, on any operating system: directly, through OAuthAspNetCore with `--back-end`, as in `dotnet run -- GitHub --back-end`, or [with a device code](device-flow.md) with `--device` |
| [OAuthDesktop](../../../samples/OAuthDesktop) | Desktop sign-in from Windows Forms on .NET, which [keeps the user signed in](keeping-users-signed-in.md) |
| [OAuthWinForms](../../../samples/OAuthWinForms) | Desktop sign-in from Windows Forms on .NET Framework 4.8 |
| [OAuthAspNetCore](../../../samples/OAuthAspNetCore) | ASP.NET Core: a page that lists the configured providers, a [cookie that keeps the user signed in](aspnetcore.md#sign-the-user-in-to-your-application), a protected profile page and signing out. It also has the relay endpoints for OAuthMaui and OAuthConsole. |
| [OAuthBrowser](../../../samples/OAuthBrowser) | An Avalonia.Browser application on WebAssembly: sign-in through a popup, and Google's access token. Run it with `dotnet run`; it serves `https://localhost:7280`. |
| [OAuthMaui](../../../samples/OAuthMaui) | .NET MAUI: direct and back-end relay sign-in on Android, iOS and Mac Catalyst, direct loopback and back-end relay sign-in on Windows. It needs the MAUI workload and is not part of the solution. |

[LoopbackRedirectProbe](../../../tools/LoopbackRedirectProbe/README.md) checks whether a provider accepts a loopback
redirect URI before you build on it.

## Settings

The samples and the loopback redirect probe read their provider settings from one `OAuthConfig.json` in the repository
root. Copy `OAuthConfig.example.json` to `OAuthConfig.json` and fill it in; the build copies the file to the output
folder of each project. `OAuthConfig.json` is ignored by git; keep credentials out of `OAuthConfig.example.json`.

Every provider holds one client per client type, because a provider registers desktop, web and mobile clients
separately:

```json
{
  "Providers": {
    "Okta": {
      "Domain": "",
      "Desktop": { "ClientId": "", "RedirectUri": "http://localhost:53682/callback" },
      "Web": { "ClientId": "", "ClientSecret": "", "RedirectUri": "https://localhost:7032/auth/callback" }
    }
  }
}
```

- The console and Windows Forms samples and the probe read `Desktop`, and the ASP.NET Core sample reads `Web`. A client
  section takes the properties of that provider's options type, such as `Scopes` and `UsePkce`, and what it leaves out
  keeps the default of the type.
- The fields both clients share, none of which are credentials, sit in the provider section: `Domain` for Auth0 and
  Okta, `AuthorizationServerId` for Okta, and `Tenant` for Azure. Anything else there is an error, so credentials cannot
  end up shared by accident.
- A provider whose back end registers one client for both, such as a LINE channel with two callback URLs, gets the same
  `ClientId` and `ClientSecret` in both sections.
- A section whose `ClientId` is still empty is skipped, so the samples offer only the providers you filled in.
- The OAuthBrowser sample reads `Browser`, whose redirect URI is the callback page of `Polhem.OAuth2.Wasm`, such as
  `https://localhost:7280/_content/Polhem.OAuth2.Wasm/callback.html`. Like an `iOS` or `Android` section, it cannot hold a
  `ClientSecret`. Its build embeds only `ClientId`, `RedirectUri`, `Scopes`, `UsePkce` and the shared fields of the `Browser`
  sections, and fails if they would hold a field whose name contains `Secret` or `PrivateKey`. It gets Google's access token
  with `AuthorizeImplicitAsync`, and signs in to the other providers
  ([.NET in the browser](browser.md#providers)).
- OAuthConsole with `--device` reads `Device`, which has no `RedirectUri`. Only Google issues a client secret for it.
- The OAuthMaui sample reads `iOS` on iOS and Mac Catalyst, `Android` on Android, and `Desktop` on Windows. It also reads the
  `ClientId` of each `Web` section, to offer a sign-in through the back end for the providers that have one. An `iOS` or
  `Android` section cannot hold a `ClientSecret`, because an application cannot keep one: loading such a file fails. The
  build of OAuthMaui packages only `ClientId`, `RedirectUri`, `Scopes`, `UsePkce` and the shared fields, and fails if the
  packaged settings would hold a field whose name contains `Secret` or `PrivateKey`.
  Google and LINE refuse a direct redirect to an Android application
  ([ADR-006](../../adr/adr-006-app-sign-in.md)), so they have no `Android` section, and the sample signs in to them through
  the back end there. GitHub and Apple require the client secret, so they have neither an `iOS` nor an `Android` section.
- Apple's `Web` section names the `.p8` file in `PrivateKeyPath`, a path outside the repository such as
  `~/.config/polhem-oauth2/AuthKey_<key id>.p8`, and the sample reads the key from it. A `PrivateKey` written into the settings
  file is an error. Apple refuses a localhost return URL, so point `RedirectUri`, and `AppRelay.BackendUrl` for the relay, at a
  public https host that forwards to the ASP.NET Core sample, such as a tunnel.
- The top-level `AppRelay` section configures the back-end relay: `BackendUrl` is where the ASP.NET Core sample runs, and
  `RedirectUri` is the relay callback of the application, which the ASP.NET Core sample registers with
  `AddOAuth2AppRelay`. The optional `DesktopRedirectUri`, such as `http://127.0.0.1/callback`, is the loopback redirect URI of
  OAuthConsole with `--back-end` and of OAuthMaui on Windows; the ASP.NET Core sample registers it as well, without a port,
  so any port is accepted. The relay runs over HTTPS, so the simulator or emulator must trust the ASP.NET Core development
  certificate. On the Android emulator, run `adb reverse tcp:7032 tcp:7032` so that `localhost` reaches the host.
