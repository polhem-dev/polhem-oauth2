# LINE

**English** | [繁體中文](../../zh-TW/providers/line.md)

`LineOAuth2Options` signs in with a LINE account through a LINE Login channel. The provider name of its results is `LINE`.

## Options

`ClientId` and `RedirectUri` are required, and `ClientSecret` is set for desktop and web clients. The options shared by every
provider are described in [Options](../guides/options.md).

## Desktop and console applications

| Registration | Redirect URI | Port |
|--------------|--------------|------|
| LINE Login channel, Callback URL | `http://localhost:53682/callback` | Must match |

- This registration was tested on 2026-09-14 ([ADR-004](../../adr/adr-004-system-browser-loopback.md)).
- Include the Mobile app type in the channel. In the test of 2026-09-26, a channel of the Web app type alone exchanged the
  code without the client secret but refused a refresh without it, so `LoopbackOAuth2Client` sends the secret to LINE when it
  is set.

## .NET MAUI applications

- iOS and Mac Catalyst sign in directly with the redirect URI `line3rdp.<bundle id>://auth`, registered as the iOS bundle ID of
  the channel.
- Android signs in through the back end. LINE refused a redirect to an Android application ("Invalid redirect custom scheme").
- LINE refused a plain custom scheme on every platform tested.

See [.NET MAUI applications](../guides/maui.md) and the tests in [ADR-006](../../adr/adr-006-app-sign-in.md).

## Web applications

Register the callback URL as a Callback URL of the channel, and follow the guide for [ASP.NET Core](../guides/aspnetcore.md)
or [ASP.NET (System.Web)](../guides/aspnet-system-web.md). One channel can serve the desktop and the web clients with two
callback URLs.

## Tokens and users

- LINE issued a refresh token in the test of 2026-09-26 ([ADR-004](../../adr/adr-004-system-browser-loopback.md)).
- `UserId` is the same in every channel of one provider.
- LINE returns the email address only in the ID token, and only when the channel may read it and the user agreed. The
  library reads it from the ID token that the token endpoint returned, and checks that the token was issued to the client,
  but does not check its signature.

## Revoke a token

`RevokeTokenAsync` revokes a token with the parameters of LINE, which differ from the standard. See
[Revoke a token](../guides/results-and-errors.md#revoke-a-token).

- LINE documents the revocation of an access token only. The library sends a refresh token as `refresh_token`, a parameter that LINE's
  error message names and its documentation does not.
- LINE answers `invalid_request` for a token that is already invalid, as it does for a wrong request, so that is an `OAuth2Exception`.
- A channel of the Web app type alone needs the client secret for this request as well.
- This was not tested with a valid token yet ([ADR-015](../../adr/adr-015-token-revocation.md)).

## In the browser

LINE requires the client secret at its token endpoint even with PKCE, and supports only `response_type=code`, so a browser
application signs in through a back end ([ADR-012](../../adr/adr-012-browser-sign-in.md)).

## Applications with a back end

An application with a back end of its own has the back end sign in: a web front end through the web sign-in, and a desktop or
mobile application through the back-end relay. See [Applications with a back end](../guides/separate-back-end.md).
