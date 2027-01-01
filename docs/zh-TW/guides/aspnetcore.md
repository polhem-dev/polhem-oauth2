# ASP.NET Core

[English](../../en/guides/aspnetcore.md) | **繁體中文**

加入 Polhem.OAuth2.AspNetCore 套件，為每個 provider 註冊一個 client，再從登入端點導向 provider：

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

- `AddOAuth2Client` 會註冊 client、`OAuth2Manager` 與 ASP.NET Core 的 data protection。client 在呼叫當下就建立，
  所以 options 不合法時應用程式在啟動時就會停下來。另外可以傳入選填的 `HttpClient`；client 會在應用程式的整個生命週期持有它，
  所以來自 `IHttpClientFactory` 的 `HttpClient` 會活得比它的 handler 久；改用 `AddOAuth2ClientWithHttpClientFactory` 傳入
  每次請求取得 client 的函式，factory 才會生效。除非應用程式需要自己的，否則不要傳：
  預設的 `HttpClient` 會定期汰換連線池裡的連線以跟上 DNS 變更，`new HttpClient()` 不會。
  預設的 `HttpClient` 也不跟隨轉址，以免把 token 請求的本文轉送出去；自己的 `HttpClient` 基於同樣理由，請把 handler 的 `AllowAutoRedirect` 設為 false。
- `oauth2Manager.GetClient("Google")` 取得 client，例如用來呼叫 `RefreshTokenAsync` 或
  [`RevokeTokenAsync`](results-and-errors.md#撤銷-token)。[`TokenSession`](keeping-users-signed-in.md) 不適用於網頁應用程式，因為它要保管許多使用者的 token：
  請為每位使用者分別保存，並確保同時只有一個請求在更新。
- `OAuth2Manager` 的公開成員都是 virtual，protected 建構式會建立一個沒有任何 client 的 manager。測試 controller 時，可以傳入繼承它、
  只覆寫測試需要之成員的類別，不需要 service provider，也不需要真的登入 provider。
- ASP.NET Core 自己也有一個 `AuthorizationResult`，位於 `Microsoft.AspNetCore.Authorization`，也就是 `[Authorize]` 所在的命名空間。
  同一個檔案兩個命名空間都匯入、又寫出型別名稱時，會得到 CS0104 錯誤。改用 `var` 宣告變數，或加上
  `using AuthorizationResult = Polhem.OAuth2.AuthorizationResult;`。
- 以 form POST 導回的 provider（例如 [Sign in with Apple](../providers/apple.md)），回呼要同時接受 GET 與 POST，並排除在
  antiforgery 驗證之外；見[網頁應用程式：登入狀態怎麼保存](web-sign-in-state.md)。
- 從導向到回呼之間登入狀態怎麼保存，以及多台伺服器需要什麼，見[網頁應用程式：登入狀態怎麼保存](web-sign-in-state.md)。
  .NET MAUI 應用程式可以經由這個後端登入；見[.NET MAUI 應用程式](maui.md#經由後端中轉登入)。

## 執行期會變動的 provider

`AddOAuth2Client` 註冊的是啟動時就知道的 client。provider 由管理者設定（例如存在資料庫）時，改為實作 `IOAuth2ClientSource`，新增、修改或停用
provider 都不必重新啟動：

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

- **使用名稱以 `Async` 結尾的方法。** 其他方法（例如 `CreateAuthorizationUrl`）只認得 `AddOAuth2Client` 的 client。回呼不必改，中轉的
  `RedirectToAppAsync` 與 `RedeemAppCodeAsync` 也一樣。
- 登入開始時與回呼時都會查詢來源，所以讀取較慢的內容要快取。不要在每次請求呼叫 `FromDiscoveryAsync`：在管理者儲存 provider 時讀取文件，而且只讓
  管理者決定網址。
- 換了 client ID、端點或 issuer，或來源不再回傳該 provider 時，進行中的登入會結束：在送出授權碼之前回傳失敗結果，使用者重新登入即可。更換
  client secret 不影響。
- 來源只建立一次。需要資料庫 context 之類的 scoped 服務時，在每次呼叫以 `IServiceScopeFactory` 建立 scope。
- 名稱可能來自請求，要當成外部輸入：以參數傳給資料庫，並且完全相符才算找到。不分大小寫的資料庫，會在 `Google` 已用 `AddOAuth2Client` 註冊時，
  替 `google` 找到資料。
- **能設定端點的人，就能決定誰可以登入。** 填入某家 provider 的 `Issuer`，再配上自己的 token 端點，就能冒充那家 provider 的任何使用者。所以只讓
  管理者輸入 provider 的網址，issuer 與端點都從它的 discovery 文件取得，而且只把這個權限給可以信任到能管理所有帳號的管理者。
- **保存的 token 屬於核發它的 provider。** 要保存 refresh token 時，一併保存 issuer，並在以 `GetClientAsync` 的 client 更新或撤銷之前比對，因為
  那個名稱屆時可能已是另一家 provider。
- 來源擲出的例外（例如資料庫錯誤）會從 `CompleteAuthorizationAsync` 傳出。使用中轉時，請接住它並呼叫
  `RedirectToAppAsync(HttpContext, AuthorizationResult.Failure(exception))`，否則桌面應用程式會一直等到逾時。
- 在回呼與 `RedeemAppCodeAsync` 之間停用 provider，或把名稱改給另一家 provider，不會被發現。有需要時請在兌換時檢查 provider，並拒絕 `Issuer` 與
  目前設定不同的使用者。
- provider 的名稱可能改變，所以用 `UserInfo.Issuer` 加 `UserInfo.UserId` 識別使用者，見[識別使用者](identifying-users.md#issuer-與-subject)。
- 資料庫裡的 client secret 要加密，也不要寫進 log。

## 讓使用者登入你的應用程式

回呼會告訴你使用者是誰。要讓他在你的應用程式保持登入，用 ASP.NET Core 自己的 cookie 驗證把結果轉成 cookie 即可，不需要其他套件。

在前面註冊 client 的程式加上下列內容。`UseAuthentication` 要在 `UseAuthorization` 之前：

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

在回呼建立 cookie：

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

接著用 `[Authorize]` 保護頁面。沒有 cookie 的使用者會被導向 `LoginPath`：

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

登出的表單放在 view 裡，ASP.NET Core MVC 的 tag helper 會加上 antiforgery token：

```cshtml
<form method="post" asp-controller="Auth" asp-action="Logout">
    <button type="submit">Sign out</button>
</form>
```

- **識別碼要包含 provider 與使用者 ID**，因為兩家 provider 可能把相同的 ID 給不同的人。有自己帳號的應用程式，在回呼以這兩個值找出或建立
  帳號，再把該帳號的 ID 放進 `NameIdentifier`。不要用 email 尋找帳號，見[識別使用者](identifying-users.md)。
- **沒有 ID 的使用者要拒絕。** provider 的回應沒有 ID 時，`UserId` 是 null。
- token 與 `RawJson` 不要放進 cookie，因為每次請求都會帶著它。之後要呼叫 provider API 的應用程式，請在伺服器端為每位使用者分別保存 token。
- 不要把 `Exception.Message` 顯示給使用者，因為裡面可能有來自 provider 的文字；請寫進 log。
- 範例登入後一律前往同一頁。ASP.NET Core 會在 `LoginPath` 加上 `ReturnUrl` 查詢參數；要回到原本頁面的應用程式須自行保存這個值，並且只在
  `Url.IsLocalUrl` 接受時才轉址，否則別人可以用你網站的連結把使用者帶到任何網站。
- 登出只會移除你應用程式的 cookie。使用者在 provider 仍是登入狀態，所以下次登入可能不需要輸入密碼。
- 應用程式同時提供[行動或桌面應用程式登入](maui.md#經由後端中轉登入)時，請在建立 cookie 之前呼叫 `RedirectToAppAsync`，這樣從那些應用程式發起的
  登入才不會讓瀏覽器也登入。

[OAuthAspNetCore](../../../samples/OAuthAspNetCore) sample 是具備這些頁面的完整應用程式。
