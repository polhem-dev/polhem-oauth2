# Sign-in with a code on another device

**English** | [繁體中文](../../zh-TW/guides/device-flow.md)

A terminal on a remote host, a container or a television has no browser that can redirect back to the application. With the
device authorization grant ([RFC 8628](https://www.rfc-editor.org/rfc/rfc8628)), also called the device flow, the application
shows a short code, the user enters it in a browser on any device, and the application gets the tokens. `DeviceOAuth2Client` in
the core package does this.

Use it only where a browser cannot redirect back. [Desktop and console applications](desktop.md) on a computer with a browser use
`LoopbackOAuth2Client`, and [.NET MAUI applications](maui.md) use `AppOAuth2Client`: read [Security](#security) for the reason.

## Signing in

```csharp
using Polhem.OAuth2;

var options = new GitHubOAuth2Options { ClientId = "your-client-id" };
var client = new DeviceOAuth2Client(options);

AuthorizationResult result = await client.SignInAsync(code =>
{
    Console.WriteLine($"Open {code.VerificationUri} and enter the code {code.UserCode}.");
    return Task.CompletedTask;
}, cancellationToken);

if (result.IsSuccess)
    Console.WriteLine($"Signed in as {result.UserInfo.UserName}.");
else
    Console.WriteLine($"The sign-in failed: {result.Exception.Message}");
```

- `RedirectUri` is not needed. The other options are the ones [every provider shares](options.md).
- `AuthorizeAsync` returns the tokens without reading the user, for an application that only calls an API.
- `RefreshTokenAsync` obtains new tokens with a refresh token, and [`RevokeTokenAsync`](results-and-errors.md#revoke-a-token) revokes one.
  A [`TokenSession`](keeping-users-signed-in.md) refreshes and stores them for you.
- A client runs one sign-in at a time. A second one throws an `InvalidOperationException`.
- The [OAuthConsole sample](samples.md) signs in this way with `dotnet run -- GitHub --device`.

## Showing the code

The function you pass receives a `DeviceCodeInfo`:

| Property | What it is |
|----------|------------|
| `UserCode` | The code the user enters. Show it as it is: some providers tell upper and lower case apart |
| `VerificationUri` | The address to open, always `https`. It can change, so do not write it into the application |
| `VerificationUriComplete` | The address with the code in it, for a QR code or a link, or null when the provider has none |
| `ExpiresAt` | When the code expires |

- The client starts to ask the provider when the returned task completes. Complete it once the code is on the screen, not when the
  user closes the window.
- Do not expect the function to run on the thread of the caller. An application with a user interface goes to its UI thread itself, for
  example with `Dispatcher.InvokeAsync` or `MainThread.InvokeOnMainThreadAsync`.
- When you use `VerificationUriComplete`, show `UserCode` as well, so that the user can compare it with the one on the page.

## Waiting

The client asks the provider at the interval it names, 5 seconds if it names none, and slows down when told to. A lost
connection or a server error does not end the sign-in: the client asks again, less often, up to a minute apart, until
the code expires. An application that the system suspends in the meantime, as iOS does while the user is in the browser, continues when it
returns, or ends the sign-in if the code has expired by then.

`SignInAsync` therefore can take as long as the code is valid, often 15 minutes. Pass a `CancellationToken` and offer the user
a way to cancel. An `HttpClient` of your own needs a finite `Timeout`, because a request that never ends stops the waiting.
Turn off redirects in its handler with `AllowAutoRedirect = false`, so that no redirect takes the secret codes elsewhere.

A wrong `TokenEndpoint` that answers without an OAuth2 error counts as a failure that may pass, so the sign-in ends only
when the code expires. The inner exception of the `TimeoutException` then shows the cause.

## Results

| `Exception` of the result | What happened |
|---------------------------|---------------|
| `OAuth2Exception` with `Error` | The user declined (`access_denied`, or `authorization_declined` from Microsoft Entra ID), or the provider refused the client |
| `OAuth2Exception` without `Error` | The provider's response cannot be used, for example because its verification address is not `https` |
| `TimeoutException` | The code expired. The inner exception is the last failure, when the provider could not be reached at the end |
| `OperationCanceledException` | The `CancellationToken` was canceled, or your function threw this exception. Without either, a request for the code or the user timed out |
| `HttpRequestException`, `JsonException` | The code could not be requested, or the user could not be read after the approval |

Any other exception of your function propagates. See [Results, tokens and errors](results-and-errors.md).

## Providers

| Provider | What to register | Client secret |
|----------|------------------|---------------|
| [GitHub](../providers/github.md#sign-in-with-a-device-code) | A GitHub App or OAuth App with Device Flow enabled | Leave it empty |
| [Google](../providers/google.md#sign-in-with-a-device-code) | An OAuth client of the type TVs and Limited Input devices | Set it |
| [Microsoft Entra ID](../providers/microsoft-entra-id.md#sign-in-with-a-device-code) | An application that allows public client flows | Leave it empty |
| [Auth0](../providers/auth0.md#sign-in-with-a-device-code) | A Native application with the Device Code grant | Leave it empty |
| [Okta](../providers/okta.md#sign-in-with-a-device-code) | A Native application with the Device Authorization grant | Leave it empty |
| [Other OpenID Connect providers](../providers/openid-connect.md#sign-in-with-a-device-code) | A public client; the discovery document names the endpoint | Not sent |
| [Other OAuth2 providers](../providers/other-oauth2.md#sign-in-with-a-device-code) | A public client; set `DeviceAuthorizationEndpoint` | Sent only with `RequiresClientSecret` |

GitHub, Google and Microsoft Entra ID were tested on 2026-12-28. **Auth0 and Okta were not:** their settings come from their
documentation. [ADR-014](../../adr/adr-014-device-flow.md) lists the results and what is open.

The options of Facebook and LINE have no device authorization endpoint, so `DeviceOAuth2Client` refuses them, as it refuses
those of Apple. Facebook has a device flow of its own that does not follow RFC 8628. When you replace the endpoints of a built-in
provider, for GitHub Enterprise Server for example, replace `DeviceAuthorizationEndpoint` too: the client refuses options
whose two endpoints are on different hosts. .NET in the browser is not supported: use [a popup](browser.md) there.

## Security

Whoever starts a device sign-in receives the tokens, and the user who enters the code cannot see who that is. An attacker can
start a sign-in, send the code to someone with a plausible story, and then use that person's account. The library cannot prevent this,
and some organizations block the flow for this reason.

- Start the flow only when the user asks for it, never at startup or because a sign-in has expired.
- Say on the screen which application the code is for, and never send it by email or chat.
- Show the user which account signed in. Someone else may have entered the code.
- An application with a back end of its own [signs in through it](separate-back-end.md) wherever a browser can redirect back.
