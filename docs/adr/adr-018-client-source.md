# ADR-018: Ask the application for the clients that change at run time, and end a sign-in whose provider changed

**English** | [繁體中文](adr-018-client-source.zh-TW.md)

## Status

Accepted (2027-01-01) for 1.11.0 ([#120](https://github.com/polhem-dev/polhem-oauth2/issues/120)). "Test results" records what was tested, and
what was not.

## Context

`OAuth2Manager` of Polhem.OAuth2.AspNetCore knew only the clients registered when the application starts. An application whose administrator sets
up the providers, and keeps them in a database, had to restart for each change.

Such an application also needs a reliable identity. It recognized a user by the provider name and the user ID, but an administrator can rename a
provider, or give the same name to another one. The issuer and the subject of the ID token do not change with the name, and the relay did
not return the issuer.

## Decision

### The manager asks a source in each request

- The application implements `IOAuth2ClientSource`, which returns the options for a client name. The manager asks it when a sign-in starts and again
  in the callback, and keeps nothing in between.
- A method that replaces a client in the manager was rejected: with several servers, each one would have to learn of a change before the
  next callback, and the client name of a callback is known only after its cookie is decrypted.
- The source returns options, not a client, so that the manager can compare them with those that the sign-in started with.
- **The lookup is asynchronous**, because settings come from a database and a discovery document. So the members that start a sign-in have counterparts
  whose names end in `Async`. The older ones stay and know the registered clients only.
- A registered client takes precedence over the source, so that a row in a database cannot replace a client of the code.

### A sign-in does not continue with another provider

The cookie of a sign-in holds a hash of the type of the options, the client ID, the authorization, token and user information endpoints, and the
issuer. The callback compares it with the options of that moment:

| Change during the sign-in | Result |
|---------------------------|--------|
| None, or the client secret, the scopes, the provider name or the redirect URI | The sign-in continues |
| Another client ID, endpoint, issuer or type of options | Fails, before the code is sent |
| The source no longer has the client, or its options cannot be used | Fails, before the code is sent |

- **Without the check, the code of one provider would go to the token endpoint of another**, together with the code verifier.
- These are failed results, as ADR-003 defines them, because an administrator can cause them at any time. A relayed sign-in returns to
  the application with an error. A registered client that is missing while there is no source is still an error in the deployment, and throws.
- The check covers registered clients too, whose settings change with a deployment. A cookie of an earlier version has no hash and is
  accepted for them.
- Any other exception of the source, such as a database that cannot be reached, propagates, because only the application knows what it means. The
  manager notes the waiting application of a relayed sign-in first, so the failure can still be returned to it.

### The user carries the issuer and the claims of the ID token

- `UserInfo.Issuer` is set only when the library compared the issuer with the options and the subject with the user ID. **A null is a statement:
  nothing vouches for an issuer.** The web sign-in and the relay return the same values. With `OAuth2Options` the mapping function of the
  application decides.
- It relies on the options. The signature of the ID token is not checked (ADR-008), so whoever sets the token endpoint and the issuer can sign in as
  any user of that issuer. The guide says to take both from the discovery document.
- Google writes its issuer with and without `https://`. `Issuer` always has the form with it, so that one user does not become two.
- `UserInfo.IdTokenClaimsJson` has the payload, for claims such as the tenant.
- `OidcOAuth2Options.RequireIdToken` refuses a token response without an ID token, which is otherwise accepted from a provider with a user
  information endpoint. It is off by default, because some providers leave the token out.

## Consequences

- The relay does not ask the source when the application redeems its code. An application that turned the provider off, or gave its
  name to another one, in the time in between has to check that itself.
- A refresh token that the application kept is not checked either: `GetClientAsync` returns the client that the name stands for now. The application
  compares the issuer before it uses the token.
- Two clients of the source that share a provider name are not noticed, because the manager sees one at a time. Applications with a source
  identify users by `Issuer` and `UserId`.
- Polhem.OAuth2.AspNet (System.Web) gets no source. It has no relay, and no application has asked for one. `UserInfo` has the new values there too.

## Test results

- Unit tests cover adding, replacing and removing a client while the application runs, each setting that ends a sign-in, a new client secret, and a
  token response without an ID token, in the web sign-in and the relay.
- On 2027-01-01 the discovery document of a tenant of Microsoft Entra ID was fetched. Its issuer equals the authority with the tenant ID, and a unit
  test signs in with its fields.
- On 2027-01-02 an account of a real tenant of Microsoft Entra ID signed in with `OidcOAuth2Options` and a client secret, through a client source and
  the relay of ASP.NET Core with `RequireIdToken` ([polhem-dev/polhem#892](https://github.com/polhem-dev/polhem/pull/892)). `UserInfo.Issuer` was the
  issuer of the tenant. After the client secret was replaced by a wrong one while the application ran, the next sign-in failed with `invalid_client`.
- **Not tested:** that an account of another tenant is refused, with a real tenant. A unit test covers an ID token of another issuer.
