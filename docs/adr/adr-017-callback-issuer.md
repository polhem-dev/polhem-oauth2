# ADR-017: Check the issuer of the redirect only for providers that the application configures itself

**English** | [繁體中文](adr-017-callback-issuer.zh-TW.md)

## Status

Accepted (2026-12-29) for 1.10.0 ([#114](https://github.com/polhem-dev/polhem-oauth2/issues/114)). "Test results" records what was
tested, and what was not.

## Context

An application that signs in with several providers can be the target of a mix-up attack (RFC 9700, section 4.4):

1. The user chooses provider B, which is malicious or was compromised.
2. B sends the user on to provider A, with the client ID that the application has at A, and with the state and the PKCE challenge of the
   sign-in at B.
3. A returns its code to the application. The state matches, so the application sends the code to the token endpoint of B.

**PKCE does not prevent this.** B passes the challenge on to A, and the application sends B the code verifier together with the code. A web
application still has its client secret at A, which B does not know. A desktop or mobile application has nothing.

RFC 9207 closes the gap: the provider names itself in the `iss` parameter of the redirect, and the client compares it with the provider that
the sign-in started with. Its section 2.4 asks every client that supports the parameter to compare it. ADR-008 had left it out.

## Decision

### Only OidcOAuth2Options and OAuth2Options check it

- The provider that the user chose has to be the malicious one, because the code goes to its token endpoint. **A code from a sign-in with
  Google goes only to Google**, so a check there would protect nothing.
- In this attack Google and GitHub are provider A. It is enough that they send `iss`: the client of B compares it.
- Checking them would have a cost. An issuer written into the library fails every sign-in when the provider changes it, until the
  application gets a new version of the library.
- This departs from the letter of RFC 9207, section 2.4, for the built-in providers.

### The rules

They apply after the state matched and before an error of the provider is reported, to the code flow and to the implicit grant.

| `Issuer` of the options | `iss` of the redirect | Result |
|-------------------------|-----------------------|--------|
| Set | Equal | The sign-in continues |
| Set | Different, empty or repeated | Fails, also when the redirect has an error |
| Set | Missing, with `RequireCallbackIssuer` | Fails; an error of the provider is reported as that error |
| Set | Missing, without `RequireCallbackIssuer` | The sign-in continues |
| Empty | Anything | Not checked |

- The values are compared ordinally, and a trailing slash counts: RFC 9207 asks for a simple string comparison.
- A failure is an `OAuth2Exception`, and nothing is sent to the token endpoint. Its message names the expected issuer and leaves out
  the one received, which whoever sent the redirect chose.
- An error without `iss` has no code to protect, and an application has to tell a user who declined from a failed sign-in.
- **A repeated `iss` does not match**, although of other repeated parameters the first counts, or none in the web packages. A provider that
  accepts an extra query in the redirect URI would otherwise let an attacker put the expected value in front of the real one.
- Options without an issuer do not refuse a redirect that has one. That would be safer, but a sign-in would stop working on the day
  its provider starts to send the parameter.

### The discovery document turns the requirement on

- `FromDiscoveryAsync` sets `RequireCallbackIssuer` when the document has `authorization_response_iss_parameter_supported: true`. An
  application can set it back to `false` for a provider that announces the parameter and does not send it.
- A value that is not a Boolean makes the document invalid, as a malformed list does (ADR-008), so that it cannot turn the check off.

### Applications that read the redirect themselves

`AuthorizationCallback` has a constructor that takes the issuer. The older ones stay and leave it null, which means "missing", so with
`RequireCallbackIssuer` the sign-in fails until the application passes it.

## Consequences

- **What stays open:** when provider A does not send `iss`, as LINE, Facebook, Apple and Microsoft Entra ID do not according to
  their discovery documents, only `RequireCallbackIssuer` on the client of B notices the attack. A web application also has its
  client secret at A.
- The check is a breaking change, which ADR-010 allows: a wrong `Issuer` that nothing compared before now fails the sign-in.
- Separate redirect URIs for each provider, the other defense of RFC 9700, stay the choice of the application.

## Test results

- Unit tests cover each row of the table for both options types, with and without reading the user, and that a failure sends no request. One
  reproduces the attack.
- The fake provider sends `iss` for its OpenID Connect and OAuth2 modes. A sign-in to the OAuth2 mode, which requires it, succeeded in Chromium,
  Firefox and WebKit.
- Keycloak 26.4 on 2026-12-29: `FromDiscoveryAsync` set `RequireCallbackIssuer`, and a sign-in with `AppOAuth2Client` succeeded with an `iss`
  equal to the issuer of the document. An error redirect had the parameter too. With a trailing slash added to `Issuer` the sign-in failed.
- On 2026-12-29 the discovery documents of Google (`https://accounts.google.com`) and GitHub (`https://github.com/login/oauth`) announced
  the parameter, and the redirect of a successful sign-in to each had an `iss` equal to the issuer of its document. An error redirect of Google,
  `interaction_required`, had none, which is why an error without `iss` is reported as that error.
- **Not tested:** the check on Android, iOS, Mac Catalyst and Windows, and an error redirect of GitHub.
