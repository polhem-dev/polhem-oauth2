# ASP.NET Core

**English** | [繁體中文](../../zh-TW/guides/aspnetcore.md)

Add the Polhem.OAuth2.AspNetCore package, register a client for each provider, and redirect to the provider from a
sign-in endpoint:

```csharp
using Polhem.OAuth2;

builder.Services.AddControllers();
builder.Services.AddOAuth2Client("Google", new GoogleOAuth2Options
{
    ClientId = "your-client-id",
    ClientSecret = "your-client-secret",
    RedirectUri = "https://localhost:7032/auth/callback"
});

var app = builder.Build();
app.MapControllers();
```

```csharp
using Microsoft.AspNetCore.Mvc;
using Polhem.OAuth2;
using Polhem.OAuth2.AspNetCore;

public class AuthController(OAuth2Manager oauth2Manager) : ControllerBase
{
    [HttpGet("/auth/login")]
    public IActionResult Login()
    {
        return Redirect(oauth2Manager.CreateAuthorizationUrl(HttpContext, "Google"));
    }

    [HttpGet("/auth/callback")]
    public async Task<IActionResult> Callback()
    {
        AuthorizationResult result = await oauth2Manager.CompleteAuthorizationAsync(HttpContext, HttpContext.RequestAborted);
        return result.IsSuccess
            ? Content($"{result.UserInfo.UserId} {result.UserInfo.UserName} {result.UserInfo.Email}")
            : Content($"The sign-in failed: {result.Exception.Message}");
    }
}
```

- `AddOAuth2Client` registers the client, `OAuth2Manager` and ASP.NET Core data protection. The client is created by the
  call, so invalid options stop the application at startup. It takes an optional `HttpClient`, which the client keeps for
  the life of the application, so one from `IHttpClientFactory` would outlive its handler; `AddOAuth2ClientWithHttpClientFactory`
  takes a function that returns the client for each request instead, which honors the factory. Pass none unless the application
  needs its own: the default replaces its pooled connections regularly to follow DNS changes, which `new HttpClient()` does not.
  The default also does not follow redirects, which would resend the body of a token request; set `AllowAutoRedirect` to false
  on the handler of a client of your own for the same reason.
- `oauth2Manager.GetClient("Google")` returns the client, for example to call `RefreshTokenAsync` or
  [`RevokeTokenAsync`](results-and-errors.md#revoke-a-token). [`TokenSession`](keeping-users-signed-in.md) does not cover a web application,
  which keeps the tokens of many users: store them for each user, and make sure that only one request refreshes them at a time.
- The public members of `OAuth2Manager` are virtual, and a protected constructor creates a manager with no clients. A test
  of a controller can pass a class derived from it that overrides what the test needs, without a service provider or a
  provider to sign in to.
- ASP.NET Core has an `AuthorizationResult` of its own, in `Microsoft.AspNetCore.Authorization`, the namespace of `[Authorize]`.
  A file that imports both namespaces and names the type gets error CS0104. Declare the variable with `var`, or add
  `using AuthorizationResult = Polhem.OAuth2.AuthorizationResult;`.
- A provider that returns with a form POST, such as [Sign in with Apple](../providers/apple.md), needs its callback mapped
  for GET and POST and left out of antiforgery validation; see
  [Web applications: how a sign-in is kept](web-sign-in-state.md).
- How the sign-in is kept between the redirect and the callback, and what several servers need, is described in
  [Web applications: how a sign-in is kept](web-sign-in-state.md). A .NET MAUI application can sign in through this back end;
  see [.NET MAUI applications](maui.md#signing-in-through-the-back-end).

## Providers that change while the application runs

`AddOAuth2Client` registers clients that are known at startup. When an administrator sets up the providers, for example in a database, implement
`IOAuth2ClientSource` instead. A provider can then be added, changed or turned off without a restart:

```csharp
using Polhem.OAuth2;
using Polhem.OAuth2.AspNetCore;

public class DatabaseClientSource(ProviderSettingsCache settings) : IOAuth2ClientSource
{
    public async Task<OAuth2OptionsBase?> GetOptionsAsync(string clientName, CancellationToken cancellationToken)
    {
        // ProviderSettingsCache is yours: the rows, and the endpoints of each discovery document.
        var provider = await settings.FindAsync(clientName, cancellationToken);
        if (provider is null || !provider.Enabled)
            return null;

        return new OidcOAuth2Options
        {
            ProviderName = provider.Name,
            Issuer = provider.Issuer,
            AuthorizationEndpoint = provider.AuthorizationEndpoint,
            TokenEndpoint = provider.TokenEndpoint,
            UserInfoEndpoint = provider.UserInfoEndpoint,
            RequireCallbackIssuer = provider.RequireCallbackIssuer,
            ClientAuthentication = provider.ClientAuthentication,
            RequireIdToken = true,
            ClientId = provider.ClientId,
            ClientSecret = provider.ClientSecret,
            RedirectUri = "https://app.example.com/auth/callback"
        };
    }
}
```

```csharp
builder.Services.AddOAuth2ClientSource<DatabaseClientSource>();
```

```csharp
[HttpGet("/auth/login/{name}")]
public async Task<IActionResult> Login(string name)
{
    if (await oauth2Manager.GetClientAsync(name, HttpContext.RequestAborted) is null)
        return NotFound();
    return Redirect(await oauth2Manager.CreateAuthorizationUrlAsync(HttpContext, name, HttpContext.RequestAborted));
}
```

- **Use the methods whose names end in `Async`.** The others, such as `CreateAuthorizationUrl`, know only the clients of `AddOAuth2Client`. The callback
  stays as it is, and so do `RedirectToAppAsync` and `RedeemAppCodeAsync` of the relay.
- The source is asked when a sign-in starts and again in its callback, so cache what is slow to read. Do not call `FromDiscoveryAsync` in each
  request: read the document when the administrator saves the provider, and let only an administrator choose the address.
- Another client ID, endpoint or issuer ends the sign-ins in progress, and so does a provider that the source no longer returns. The result is a failed
  one, before the code is sent, and the user starts again. A new client secret ends nothing.
- The source is created once. To use a scoped service such as a database context, create a scope with `IServiceScopeFactory` in each call.
- The name can come from the request, so treat it as input: pass it to the database as a parameter, and compare it exactly. A database that
  ignores letter case would find a row for `google` when `Google` is registered with `AddOAuth2Client`.
- **Whoever sets the endpoints decides who signs in.** With an `Issuer` of one provider and a token endpoint of their own, they could sign in as any of its
  users. So let the administrator enter only the address of the provider, take the issuer and the endpoints from its discovery document, and give that
  right only to administrators who are trusted with every account.
- **A stored token belongs to the provider that issued it.** When you keep refresh tokens, keep the issuer with them, and compare it before you refresh or
  revoke one with the client of `GetClientAsync`, because the name can stand for another provider by then.
- An exception of the source, for example from the database, propagates from `CompleteAuthorizationAsync`. With the relay, catch it and call
  `RedirectToAppAsync(HttpContext, AuthorizationResult.Failure(exception))`, or the desktop application waits until it times out.
- A provider that was turned off, or a name that was given to another provider, between the callback and `RedeemAppCodeAsync` is not noticed. Check the
  provider there when that matters, and refuse a user whose `Issuer` is not the one of its settings.
- Identify the users by `UserInfo.Issuer` and `UserInfo.UserId`, because the name of a provider can change: see
  [Identifying users](identifying-users.md#issuer-and-subject).
- Keep the client secrets encrypted in the database, and out of the log.

## Sign the user in to your application

The callback returns who the user is. To keep that user signed in to your application, turn the result into a cookie with ASP.NET Core's
own cookie authentication. Your application needs no other package.

Add these lines to the ones above that register the client. `UseAuthentication` comes before `UseAuthorization`:

```csharp
using Microsoft.AspNetCore.Authentication.Cookies;

// AddControllersWithViews instead of AddControllers, because signing out uses an antiforgery token.
builder.Services.AddControllersWithViews();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/auth/login";
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    });

var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
```

Create the cookie in the callback:

```csharp
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Polhem.OAuth2.AspNetCore;

public class AuthController(OAuth2Manager oauth2Manager, ILogger<AuthController> logger) : Controller
{
    [HttpGet("/auth/login")]
    public IActionResult Login()
    {
        return Redirect(oauth2Manager.CreateAuthorizationUrl(HttpContext, "Google"));
    }

    [HttpGet("/auth/callback")]
    public async Task<IActionResult> Callback()
    {
        var result = await oauth2Manager.CompleteAuthorizationAsync(HttpContext, HttpContext.RequestAborted);
        if (!result.IsSuccess || string.IsNullOrEmpty(result.UserInfo.UserId))
        {
            logger.LogWarning(result.Exception, "The sign-in failed or returned no user ID.");
            return Redirect("/");
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, $"{result.ProviderName}:{result.UserInfo.UserId}"),
            new(ClaimTypes.Name, result.UserInfo.UserName ?? "")
        };
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
        return Redirect("/profile");
    }

    [HttpPost("/auth/logout")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return Redirect("/");
    }
}
```

`[Authorize]` then protects a page. A user without the cookie is sent to `LoginPath`:

```csharp
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

public class ProfileController : Controller
{
    [Authorize]
    [HttpGet("/profile")]
    public IActionResult Index()
    {
        return Content($"Signed in as {User.Identity?.Name}");
    }
}
```

The form that signs the user out is in a view, where the tag helpers of ASP.NET Core MVC add the antiforgery token:

```cshtml
<form method="post" asp-controller="Auth" asp-action="Logout">
    <button type="submit">Sign out</button>
</form>
```

- **The identifier holds the provider and the user ID**, because two providers can give the same ID to different people. An
  application with accounts of its own finds or creates the account for these two values in the callback, and puts the ID of that account in
  `NameIdentifier` instead. Do not look an account up by the email address: see [Identifying users](identifying-users.md).
- **Refuse a user without an ID.** `UserId` is null when the provider's response has none.
- Keep the tokens and `RawJson` out of the cookie, which travels with every request. An application that calls the provider's API
  later stores the tokens on the server, for each user.
- Do not show `Exception.Message` to the user, because it can hold text from the provider. Write it to the log.
- The example always goes to the same page after a sign-in. ASP.NET Core adds a `ReturnUrl` query parameter to `LoginPath`; an application that
  wants to return there keeps the value itself, and redirects only when `Url.IsLocalUrl` accepts it. Otherwise a link to your site could send
  the user to any other one.
- Signing out removes the cookie of your application. The user stays signed in to the provider, so the next sign-in may need no password.
- An application that also signs in [mobile or desktop applications](maui.md#signing-in-through-the-back-end) calls
  `RedirectToAppAsync` before it creates the cookie, so that their sign-in does not sign the browser in.

The [OAuthAspNetCore](../../../samples/OAuthAspNetCore) sample is a complete application with these pages.
