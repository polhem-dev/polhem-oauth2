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
