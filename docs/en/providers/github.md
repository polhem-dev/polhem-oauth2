# GitHub

**English** | [繁體中文](../../zh-TW/providers/github.md)

`GitHubOAuth2Options` signs in with a GitHub account through a GitHub App or an OAuth App. The provider name of its results is
`GitHub`.

## Options

- `ClientId` and `RedirectUri` are required. Set `ClientSecret` as well: GitHub requires it for every code exchange,
  though not for a [sign-in with a device code](#sign-in-with-a-device-code). The
  options shared by every provider are described in [Options](../guides/options.md).
- The options ask for the scopes `read:user user:email`. A GitHub App ignores scopes and takes its permissions from its
  settings: give it the read-only Email addresses permission, or the user information has no email address when the user
  keeps it private.

## Desktop and console applications

| Registration | Redirect URI | Port |
|--------------|--------------|------|
| GitHub App or OAuth App, callback URL, registered as `http://127.0.0.1/callback` | `http://127.0.0.1:0/callback` | Any port was accepted. The host must match: `localhost` did not come back |

- This registration was tested on 2026-10-15 ([ADR-004](../../adr/adr-004-system-browser-loopback.md)).
- `LoopbackOAuth2Client` sends the client secret to GitHub; without it the token endpoint answered
  `incorrect_client_credentials`. The secret ships with the application, so a desktop application with a back end of its own
  signs in through it instead: see [Signing in through the back end](../guides/desktop.md#signing-in-through-the-back-end).

## .NET MAUI applications

Applications sign in to GitHub through the back end, or [with a device code](#sign-in-with-a-device-code), and `AppOAuth2Client` refuses `GitHubOAuth2Options` with an
`ArgumentException`. GitHub redirected to a custom scheme of the application, but refused
the code exchange without the client secret, which an application cannot keep. See
[.NET MAUI applications](../guides/maui.md#signing-in-through-the-back-end) and the tests in
[ADR-006](../../adr/adr-006-app-sign-in.md).

## Sign in with a device code

Turn on Device Flow in the settings of the GitHub App or OAuth App, and sign in with `DeviceOAuth2Client`. See
[Sign-in with a code on another device](../guides/device-flow.md).

- Leave `ClientSecret` empty. GitHub asks for no client secret in this flow, nor for refreshing a token that came from it, so the
  application ships no secret. A secret that is set is sent.
- An application without a back end, including a mobile one, can sign in to GitHub this way, because no secret is involved.
- Tested on 2026-12-28 with a GitHub App: a sign-in and a refresh succeeded without the secret
  ([ADR-014](../../adr/adr-014-device-flow.md)). An OAuth App was not tested.

### Keep the user signed in without the secret

Without the client secret, GitHub answers `incorrect_client_credentials` when a refresh token is no longer valid. `TokenSession` does not take
that code for the end of a sign-in, because GitHub also answers it when the client secret is missing where it is required. Set
`IsSignInRequired`, or the user gets an error for every request and is never asked to sign in again:

```csharp
var client = new DeviceOAuth2Client(new GitHubOAuth2Options { ClientId = "your-client-id" });
var session = new TokenSession(client.RefreshTokenAsync, store, new TokenSessionOptions
{
    IsSignInRequired = ex => ex.Error == "incorrect_client_credentials"
});
```

- Do this only in an application that sends no client secret. In one that does, a wrong secret could sign out every user.
- Tested on 2026-12-29 with a GitHub App: two refreshes through a session succeeded, each with a new refresh token, and both a used refresh
  token and a made-up one got this code ([ADR-016](../../adr/adr-016-token-session.md)). The answer with a client secret was not tested.
- See [Keeping users signed in](../guides/keeping-users-signed-in.md).

## Web applications

Register the callback URL in the settings of the GitHub App or OAuth App, and follow the guide for
[ASP.NET Core](../guides/aspnetcore.md) or [ASP.NET (System.Web)](../guides/aspnet-system-web.md).

## Tokens and users

- A GitHub App issues a refresh token when it expires user tokens, which a new GitHub App does unless that is turned off.
  An OAuth App issues no refresh token.
- `UserId` is the numeric account ID, which stays when the user renames the account; the login does not, and another account
  can take it.
- When the user keeps the email address private, the library reads the primary verified address from `/user/emails`; if that
  request fails, `Email` is null and the sign-in still succeeds.

## Errors

GitHub reports some errors of its token endpoint, such as `bad_verification_code`, with status 200; they become an
`OAuth2Exception` all the same. See [Results, tokens and errors](../guides/results-and-errors.md).

## Revoke a token

GitHub has no revocation endpoint of RFC 7009, so `RevokeTokenAsync` throws `NotSupportedException`. A back end that has the client secret
can call GitHub's own [REST API](https://docs.github.com/en/rest/apps/oauth-applications) with HTTP Basic authentication, the client ID as
the user name and the client secret as the password:

- `DELETE /applications/{client_id}/token` ends one token.
- `DELETE /applications/{client_id}/grant` removes the authorization of the user, with all of the tokens.

An application without the secret sends the user to
[Applications](https://github.com/settings/applications) in the settings of GitHub instead.

## In the browser

GitHub requires the client secret for every code exchange and has no implicit grant, so a browser application signs in
through a back end ([ADR-012](../../adr/adr-012-browser-sign-in.md)).

## Applications with a back end

An application with a back end of its own has the back end sign in: a web front end through the web sign-in, and a desktop or
mobile application through the back-end relay. See [Applications with a back end](../guides/separate-back-end.md).
