# Identifying users

**English** | [繁體中文](../../zh-TW/guides/identifying-users.md)

An application that keeps accounts of its own has to recognize the same user at the next sign-in. This document says which
values to use for that, and what the library has checked about them.

- Identify a user by the provider name together with `UserInfo.UserId`, not by `Email`: an address can change, and
  providers differ in whether they verify it.
- An OpenID Connect provider (Google, Auth0, Okta, Microsoft Entra ID, Sign in with Apple and `OidcOAuth2Options`) leaves
  `Email` null when its `email_verified` claim is false. A provider that does not send the claim, such as Microsoft Entra ID,
  returns the address unmarked, so do not link a sign-in to an existing account by its address alone.
- The provider name is `AuthorizationResult.ProviderName`: `Google`, `Facebook`, `LINE`, `Azure` (Microsoft Entra ID),
  `Auth0`, `Okta`, `GitHub`, `Apple`, or the `ProviderName` of `OidcOAuth2Options` or `OAuth2Options`. It does not depend on the name a client is
  registered under.
- What `UserId` is, and where the email address comes from, differs by provider; each provider's document says so under
  "Tokens and users". For example, the `UserId` of Microsoft Entra ID and of Facebook is different for each application the
  user signs in to.
- With `OAuth2Options`, both values are what the application's `MapUser` returns. The library refuses an empty `UserId` and
  checks nothing else about them, and it does not check an ID token. Map an ID that the provider never gives to another
  account; see [Other OAuth2 providers](../providers/other-oauth2.md#mapping-the-user).
- The library reads the ID token of its own sign-in, which comes straight from the token endpoint. Sign in with Apple, and
  `OidcOAuth2Options` without a user information endpoint, take the user from it, and LINE the email address. For Google,
  Auth0, Okta, Microsoft Entra ID and `OidcOAuth2Options` with a user information endpoint, the user information must name the
  same subject as the ID token, when the response has one.
- Those checks require the ID token to be issued to the client. The issuer is checked for Google, Auth0, Sign in with Apple, and
  `OidcOAuth2Options` when `Issuer` is set; not for Okta and Microsoft Entra ID, whose issuer the options do not fix, nor for
  LINE. The signature is not checked, which a token from the token endpoint over TLS does not need.
  [ADR-008](../../adr/adr-008-generic-openid-connect-provider.md) records the checks.
- `Token.IdToken` is otherwise returned as the provider sent it; validate it before relying on its claims anywhere else, such
  as in another back end.

## Issuer and subject

An OpenID Connect provider identifies itself by its issuer, and a user by the subject, which is `UserId`. Use `UserInfo.Issuer` with `UserInfo.UserId`
instead of the provider name when that name can change, for example when an administrator sets up the providers
([Providers that change while the application runs](aspnetcore.md#providers-that-change-while-the-application-runs)).

- `Issuer` is set when the library compared the issuer of the ID token with the options: for Google, Auth0, Sign in with Apple, and `OidcOAuth2Options`
  with an `Issuer`. **Refuse a user whose `Issuer` is null** when you rely on it. With `OAuth2Options`, it is what `MapUser` sets.
- `Issuer` is only as reliable as the options: the ID token is trusted because it came from their token endpoint. Take the issuer and the endpoints from
  the discovery document, and let only trusted administrators change them.
- A provider with a user information endpoint may leave the ID token out, and `Issuer` is null then. `OidcOAuth2Options.RequireIdToken` fails such a
  sign-in.
- `IdTokenClaimsJson` holds the payload of the ID token, for example to read the tenant. The library checks the audience, the issuer as described above,
  and the subject, and no other claim.
- The back-end relay returns both values from `RedeemAppCodeAsync`.
- The subject can belong to one client ID, as with Microsoft Entra ID. When such an application gets another client ID, its users have another
  subject, and have to be linked again.
