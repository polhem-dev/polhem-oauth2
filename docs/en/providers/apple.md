# Sign in with Apple

**English** | [繁體中文](../../zh-TW/providers/apple.md)

`AppleOAuth2Options` signs in a web application with an Apple Account through OpenID Connect. The provider name of its
results is `Apple`. The decision and the tests are recorded in [ADR-009](../../adr/adr-009-sign-in-with-apple.md).

## Options

```csharp
builder.Services.AddOAuth2Client("Apple", new AppleOAuth2Options
{
    ClientId = "com.example.web",          // the Services ID
    TeamId = "your-team-id",
    KeyId = "your-key-id",
    PrivateKey = File.ReadAllText(keyPath), // the .p8 file of the Sign in with Apple key
    RedirectUri = "https://www.example.com/auth/callback"
});
```

- The library signs the client secret with `PrivateKey` and replaces it before it expires. A client secret signed in advance
  can be set in `ClientSecret` instead, and is then yours to replace. Keep the `.p8` file out of source control, as a secret.
- Apple refuses localhost and IP return URLs, so development needs a public https host for the callback, such as a tunnel.
- The options shared by every provider are described in [Options](../guides/options.md).

## Desktop and console applications

A desktop application signs in to Apple only through its own back end, with `LoopbackRelayClient`: see
[Signing in through the back end](../guides/desktop.md#signing-in-through-the-back-end). `LoopbackOAuth2Client` refuses these
options, because Apple accepts only an https return URL on a domain name and requires the client secret for every token request.

## .NET MAUI applications

Mobile applications sign in through the back end, as
[Signing in through the back end](../guides/maui.md#signing-in-through-the-back-end) describes. `AppOAuth2Client` refuses
these options for the same reasons as the loopback client.

## Web applications

- The default scopes `name email` make Apple return to the callback with a form POST from its own site: map the callback for
  GET and POST and leave it out of antiforgery validation. See
  [Web applications: how a sign-in is kept](../guides/web-sign-in-state.md).
- Follow the guide for [ASP.NET Core](../guides/aspnetcore.md) or [ASP.NET (System.Web)](../guides/aspnet-system-web.md). Another
  server framework passes the `user` field of the form to `AuthorizationCallback`; see
  [Other server frameworks](../guides/other-server-frameworks.md).

## Tokens and users

- `UserId` and `Email` come from the ID token. The name comes only with the first sign-in of a user, so store it then;
  `UserName` is null afterwards.
- `Email` can be an address of Apple's private email relay.
- In the test of ADR-009, Apple issued a refresh token, and a refresh returned a new access token and ID token without a new
  refresh token.

## Revoke a token

`RevokeTokenAsync` of `OAuth2Client` revokes a refresh token or an access token, with the client secret that the library signs. It
therefore runs in the back end. See [Revoke a token](../guides/results-and-errors.md#revoke-a-token).

Apple asks an application that offers Sign in with Apple to revoke the user's tokens when the user deletes the account
([Offering account deletion in your app](https://developer.apple.com/support/offering-account-deletion-in-your-app/)):

- Store the refresh token in the back end when the user signs in, encrypted like any other secret. The back-end relay hands only the
  user information to a mobile application, so the application cannot supply it later.
- When the user deletes the account, revoke the refresh token and then delete the data. After an `HttpRequestException` or
  `OperationCanceledException`, keep the token and try again later. An `OAuth2Exception` does not go away by itself: log it, and do
  not let it stop the deletion.
- For a user whose refresh token was not stored, ask for a new sign-in before the deletion, and revoke the token that it returns.

```csharp
await oauth2Manager.GetClient("Apple").RevokeTokenAsync(storedRefreshToken, TokenKind.RefreshToken);
```

This was not tested with Apple ([ADR-015](../../adr/adr-015-token-revocation.md)).

## In the browser

Sign in with Apple needs a client secret signed with a private key, so a browser application signs in through a back end
([ADR-012](../../adr/adr-012-browser-sign-in.md)).

## Applications with a back end

An application with a back end of its own has the back end sign in: a web front end through the web sign-in, and a desktop or
mobile application through the back-end relay. See [Applications with a back end](../guides/separate-back-end.md).
