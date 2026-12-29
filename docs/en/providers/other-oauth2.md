# Other OAuth2 providers

**English** | [繁體中文](../../zh-TW/providers/other-oauth2.md)

`OAuth2Options` signs in with a provider that supports the authorization code flow of OAuth 2.0 but not OpenID Connect, such
as Bitbucket Cloud. You name the provider, set its three endpoints, and map its user information.
[ADR-013](../../adr/adr-013-any-oauth2-provider.md) records the design and the tests.

## Check for OpenID Connect first

Open `<address of the provider>/.well-known/openid-configuration`. When it answers with a JSON document, use
[`OidcOAuth2Options`](openid-connect.md) instead: it needs no mapping, and it checks the ID token of each sign-in, which
`OAuth2Options` does not. Discord and Spotify, for example, publish such a document, although signing in to them with this
library was not tested.

## Options

This example is for a web application and Bitbucket Cloud. Its endpoints and fields come from Atlassian's documentation; a sign-in
to Bitbucket Cloud was not tested. `OAuth2Options` itself was tested with the OAuth2 API of GitLab.com:

```csharp
var bitbucket = new OAuth2Options
{
    ProviderName = "Bitbucket",
    ClientId = "your-client-id",
    ClientSecret = "your-client-secret",
    ClientAuthentication = ClientAuthenticationMethod.ClientSecretBasic,
    RedirectUri = "https://localhost:7032/auth/callback",
    AuthorizationEndpoint = "https://bitbucket.org/site/oauth2/authorize",
    TokenEndpoint = "https://bitbucket.org/site/oauth2/access_token",
    UserInfoEndpoint = "https://api.bitbucket.org/2.0/user",
    MapUser = user => new UserInfo(
        user.GetProperty("account_id").GetString(),
        user.TryGetProperty("display_name", out var name) ? name.GetString() : null,
        email: null,
        user.GetRawText())
};
builder.Services.AddOAuth2Client("Bitbucket", bitbucket);
```

| Option | Required | What it does |
|--------|----------|--------------|
| `ProviderName` | Yes | Names the provider in the results. Users are identified by it together with `UserId`, so give each provider a name of its own and keep it |
| `MapUser` | Yes | Turns the JSON object of the user information endpoint into a `UserInfo` |
| `PrepareUserInfoRequest` | No | Changes the user information request before it is sent, for example to add a header or to use POST |
| `Issuer` | No, but recommended with several providers | Must equal the `iss` parameter of the redirect, when the provider sends one |
| `RequireCallbackIssuer` | No, `false` by default | Refuses a redirect without `iss`. It needs `Issuer` |
| `RequiresClientSecret` | No, `false` by default | Says that the provider refuses a token request without the client secret, even with PKCE |

- The name of a provider with options of its own, such as `Google` or `GitHub`, is refused in any case. The web packages also
  refuse a second client with the same name and another token endpoint, or the same name as an `OidcOAuth2Options` client.
  Clients that share a name must also map the same ID of the same accounts, which the library cannot check.
- `Scopes` is empty by default, and the authorization request then has no `scope` parameter. Bitbucket Cloud takes the
  permissions from the settings of the OAuth consumer, so the example sets none; give the consumer the permission to read the
  account.
- The state, PKCE, the `https` endpoints and the token type are checked as for every other provider, and no option of this
  type turns a check off. `UsePkce` and the other options shared by every provider are described in
  [Options](../guides/options.md).

## Mapping the user

- Map `UserId` to an ID that the provider never gives to another account, not to a user name or an email address, which can
  change hands. A sign-in whose `UserId` is null, empty or white space fails with an `OAuth2Exception`.
- Read an optional field with `TryGetProperty`. `GetProperty` throws `KeyNotFoundException` for a missing field, which is not a
  failed result but propagates to the caller, as an error of the mapping.
- `GetString` reads only JSON strings and null. For a numeric ID, use `GetInt64().ToString(CultureInfo.InvariantCulture)`. Do not
  use `GetRawText()` for an ID: it turns a JSON null into the text `null`, which is not empty, and everyone with that response
  would share one account.
- Several sign-ins can call `MapUser` and `PrepareUserInfoRequest` at the same time, so do not change shared state in them.
- `PrepareUserInfoRequest` must not replace the request URI or set the `Host` header, because the access token would go to a server
  that was not checked; the sign-in then throws an `InvalidOperationException`. Put a fixed query in `UserInfoEndpoint`.
  Do not pass an `async` lambda: what it changes after its first `await` is not checked, and may come too late.

## Desktop and console applications

`LoopbackOAuth2Client` signs in as a public client with PKCE, without the client secret, so the provider must accept a public
client and a redirect to `http://127.0.0.1`. When the provider insists on the client secret, set `RequiresClientSecret` to
true and the client sends it. The secret then ships with the application, where anyone can extract it, so a desktop application
with a back end of its own signs in [through it](../guides/desktop.md#signing-in-through-the-back-end) instead.

## .NET MAUI applications

`AppOAuth2Client` signs in when the provider accepts a public client with PKCE and a redirect to a custom scheme or an `https`
URI of the application. With `RequiresClientSecret` set to true it refuses the options with an `ArgumentException`, because an
application cannot keep a secret; sign in [through the back end](../guides/maui.md#signing-in-through-the-back-end).

## Sign in with a device code

Set `DeviceAuthorizationEndpoint` when the provider supports the device authorization grant of RFC 8628, and sign in with
`DeviceOAuth2Client`. See
[Sign-in with a code on another device](../guides/device-flow.md). The client secret is sent only
with `RequiresClientSecret`, to both the device authorization endpoint and the token endpoint.

## Web applications

Register the callback URL with the provider, set `ClientSecret`, and follow the guide for
[ASP.NET Core](../guides/aspnetcore.md) or [ASP.NET (System.Web)](../guides/aspnet-system-web.md). The client sends the client
secret whenever it is set, whatever `RequiresClientSecret` is. 
## Several providers

When your application signs in with more than one provider, set `Issuer` if the provider documents one or publishes it as `issuer` under
`/.well-known/oauth-authorization-server` (RFC 8414), and `RequireCallbackIssuer` if it always sends `iss`. They stop a malicious provider from
obtaining the code of another one. [Several providers](openid-connect.md#several-providers) describes the attack and what stays open.

## Tokens and users

- An ID token in the token response is only passed on as `Token.IdToken`. It is not checked and does not identify the user.
- The library does not know whether the provider has verified an email address, so do not link a sign-in to an existing account
  by it unless the provider's documentation says so. See [Identifying users](../guides/identifying-users.md).
- When a value needs another request, such as the email address of a Bitbucket account, make it after the sign-in with the
  access token. In ASP.NET Core, replace the user of the result before you use it:

```csharp
AuthorizationResult result = await oauth2Manager.CompleteAuthorizationAsync(HttpContext, HttpContext.RequestAborted);
if (result.IsSuccess && result.ProviderName == "Bitbucket")
{
    // GetEmailAsync is a method of your application, which calls the provider's API.
    string? email = await GetEmailAsync(result.Token.AccessToken, HttpContext.RequestAborted);
    var user = new UserInfo(result.UserInfo.UserId, result.UserInfo.UserName, email, result.UserInfo.RawJson);
    result = AuthorizationResult.Success(result.ProviderName, result.Token, user);
}

// A desktop or mobile application that signs in through the back-end relay receives the replaced user.
if (await oauth2Manager.RedirectToAppAsync(HttpContext, result, HttpContext.RequestAborted))
    return new EmptyResult();
```

## Revoke a token

Set `RevocationEndpoint` when the provider supports RFC 7009, and call `RevokeTokenAsync`. A provider with a revocation API of its own is not
supported: call that API yourself. See [Revoke a token](../guides/results-and-errors.md#revoke-a-token).

## In the browser

`AppOAuth2Client` with `BrowserPopup.AuthenticateAsync` signs in when the provider accepts a public client with PKCE from the
browser and allows cross-origin requests to its token and user information endpoints. A provider that requires the client
secret needs a back end. See [.NET in the browser](../guides/browser.md).

## Limitations

- The token request follows RFC 6749: a form with the standard parameter names. A provider that wants JSON, or another name
  for `client_id`, is not supported, nor is a token response that nests the access token in another object.
- The user information must be one JSON object. An object inside it is fine, because `MapUser` can read it, but a response that
  is an array fails the sign-in.
- Scopes are joined with spaces. For a provider that separates them with commas, put the whole list in one element:
  `Scopes = new[] { "read,profile" }`.

## Applications with a back end

An application with a back end of its own has the back end sign in: a web front end through the web sign-in, and a desktop or
mobile application through the back-end relay. See [Applications with a back end](../guides/separate-back-end.md).
