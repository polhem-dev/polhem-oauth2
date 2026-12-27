# ADR-013: Sign in with any OAuth2 provider through options and a mapping function

**English** | [繁體中文](adr-013-any-oauth2-provider.zh-TW.md)

## Status

Accepted (2026-12-27) for 1.8.0 ([#95](https://github.com/polhem-dev/polhem-oauth2/issues/95)). "Test results" records what
was tested.

## Context

The library has options of their own for the common providers, and `OidcOAuth2Options` signs in with any provider that follows
OpenID Connect (ADR-008). A provider with OAuth2 only, such as Bitbucket Cloud or Strava, could not be signed in to: the
options base could be derived from only inside the package, and `OAuth2Provider` is internal.

What the library offers is one sign-in on every platform, not a long list of providers. It therefore builds in the common
providers and lets an application describe any other.

OpenID Connect standardizes the claims of a user. OAuth2 does not: every provider has its own endpoint, field names and, at
times, its own form of the request. So an OAuth2 provider needs code from the application where an OpenID Connect provider
needs only settings.

## Decision

### Types and names

```
OAuth2OptionsBase (abstract, constructor private protected)
├─ OAuth2Options          any OAuth2 provider
├─ OidcOAuth2Options      any OpenID Connect provider
└─ GoogleOAuth2Options …  one type for each built-in provider
```

- A name is `<provider or protocol>OAuth2Options`. Without a prefix it is any OAuth2 provider, as `OAuthOptions` stands beside
  `GoogleOptions` in ASP.NET Core. `CustomOAuth2Options` was rejected: "custom" is neither a provider nor a protocol.
- The abstract type that was `OAuth2Options` until 1.7 is now `OAuth2OptionsBase`, with its members, and the public methods that
  took it take `OAuth2OptionsBase`. This is a breaking change, which ADR-010 allows in a minor version.
- The new members are not on the base type: `MapUser` and `ProviderName` would then appear on the options of Google, where they
  have no effect.

### Options and delegates instead of inheritance

- `OAuth2Options` is sealed. `MapUser`, a `Func<JsonElement, UserInfo>`, maps the user, and `PrepareUserInfoRequest`, an
  `Action<HttpRequestMessage>`, changes the user information request.
- `OAuth2Provider` stays internal. Deriving from it would make each of its overridable members a public promise, and an
  override could remove the checks of the state, the endpoints or the token type.

### Rules

1. **The user ID is never empty.** A mapping that returns null, or a user whose ID is null, empty or white space, fails the
   sign-in with an `OAuth2Exception`. Otherwise different people would share one account.
2. **Errors of the mapping propagate.** An `OAuth2Exception` or a `JsonException` of the mapping becomes a failed result, as
   ADR-003 describes. Any other exception, such as `KeyNotFoundException`, is an error of the application.
3. **The request URI stays.** When `PrepareUserInfoRequest` replaces it, or sets the `Host` header, an `InvalidOperationException` is thrown and nothing is
   sent, because the access token would go to a server that was not checked. An `async` lambda escapes this
   check after its first `await`; the documentation says not to use one.
4. **`RequiresClientSecret`** makes `LoopbackOAuth2Client` send the client secret, as it does for GitHub and LINE (ADR-004), and
   makes `AppOAuth2Client` refuse the options, because a mobile or browser application cannot keep a secret.
5. **One name, one provider.** The names of the built-in providers are refused, and the web packages refuse two clients with one
   provider name and different providers. Case and surrounding white space do not count. The token endpoint stands for an OAuth2 provider. A client of `OAuth2Options` and
   one of `OidcOAuth2Options` never share a name, even for the same provider, because the mapped ID need not be the `sub` claim.
6. **An ID token is only passed on.** It is not checked and does not identify the user. A provider that has one belongs to
   `OidcOAuth2Options`.
7. **No scope unless set.** `Scopes` is empty by default and the request then has no `scope` parameter. `AuthorizationParameters`
   refuses the name `scope`, so that `Scopes` stays the only place that sets it.

## Out of scope

- A hook for a second request, such as the one for a private GitHub email address: the result has the access token, and a back
  end can replace the user with `AuthorizationResult.Success` before the relay stores it.
- Token requests that do not follow RFC 6749: JSON bodies, renamed parameters, nested tokens.
- A setting for the scope separator: a list separated by commas fits in one element of `Scopes`.

## Consequences

- An application adds an OAuth2 provider with one options object, and uses it with every client of the library that the
  provider's own rules allow.
- The mapping is the application's responsibility. The library cannot tell whether the mapped ID is stable or the email address
  verified; the documentation says what to look for.
- The core package and the web packages must be upgraded together, because their method signatures changed.

## Test results

- Unit tests compare the main flows of GitHub and LINE, rebuilt with `OAuth2Options`, with the built-in providers: the
  authorization URL, the token request and the user are the same, apart from the second request for a private GitHub email
  address and the LINE email address, which comes from the ID token.
- The fake provider of the tests has a plain OAuth2 mode: it refuses a request with a `scope` parameter, returns no ID token, and
  answers only a POST for the user, with field names of its own. On 2026-12-27 a direct and a relayed sign-in to it succeeded on
  an iOS 27.0 simulator and an Android 15 emulator, and a popup sign-in in Chromium, Firefox and WebKit. On Mac Catalyst the
  unit tests passed, but no sign-in was run. The Windows device tests were not run.
- On 2026-12-27 one GitLab.com application, not confidential and with one account, signed in through the loopback client with
  `OidcOAuth2Options` and with `OAuth2Options`. GitLab.com supports both, so the results can be compared. `OAuth2Options` asked for the
  scope `read_user` only, got no ID token, and mapped the numeric `id` of `/api/v4/user`. Both sign-ins used PKCE and no client
  secret, on a random port, and both refreshed. The user ID, the name and the email address were the same.
- No provider without OpenID Connect was signed in to. The endpoints and the fields of Bitbucket Cloud in the documentation come
  from Atlassian's documentation and API description.
