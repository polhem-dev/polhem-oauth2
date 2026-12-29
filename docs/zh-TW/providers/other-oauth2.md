# 其他 OAuth2 provider

[English](../../en/providers/other-oauth2.md) | **繁體中文**

`OAuth2Options` 可以登入支援 OAuth 2.0 授權碼流程、但不支援 OpenID Connect 的 provider，例如 Bitbucket Cloud。你替 provider 命名、
設定三個端點，再把它的使用者資訊對應成 `UserInfo`。設計與實測記錄在
[ADR-013](../../adr/adr-013-any-oauth2-provider.zh-TW.md)。

## 先確認有沒有 OpenID Connect

開啟 `<provider 的網址>/.well-known/openid-configuration`。回應是 JSON 文件時，請改用
[`OidcOAuth2Options`](openid-connect.md)：它不需要自己對應欄位，而且會檢查每次登入的 ID token，`OAuth2Options` 則不會。
例如 Discord 與 Spotify 都有提供這份文件，不過本函式庫沒有實際登入過這兩家。

## Options

以下以網頁應用程式與 Bitbucket Cloud 為例。端點與欄位取自 Atlassian 的文件，沒有實際登入過 Bitbucket Cloud；`OAuth2Options` 本身
則以 GitLab.com 的 OAuth2 API 實測過：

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

| Option | 必填 | 作用 |
|--------|------|------|
| `ProviderName` | 是 | 結果中的 provider 名稱。使用者以它加上 `UserId` 識別，所以每家 provider 都要有自己的名稱，而且命名後不要再改 |
| `MapUser` | 是 | 把使用者資訊端點回傳的 JSON 物件轉成 `UserInfo` |
| `PrepareUserInfoRequest` | 否 | 送出前調整使用者資訊請求，例如加標頭或改用 POST |
| `Issuer` | 否，但登入多家 provider 時建議設定 | provider 有送出 `iss` 參數時，導回的值必須與它相同 |
| `RequireCallbackIssuer` | 否，預設 `false` | 拒絕沒有 `iss` 的導回，需要設定 `Issuer` |
| `RequiresClientSecret` | 否，預設 `false` | 表示 provider 即使搭配 PKCE，也拒絕不帶 client secret 的 token 請求 |

- 有專用 options 的 provider 名稱（例如 `Google`、`GitHub`）不論大小寫都會被拒絕。網頁套件也會拒絕同名、但 token 端點不同的
  第二個 client，以及與 `OidcOAuth2Options` 的 client 同名的情況。同名的
  client 還必須對應同一批帳號的同一種 ID，這點函式庫無法檢查。
- `Scopes` 預設是空的，此時授權請求不帶 `scope` 參數。Bitbucket Cloud 的權限來自 OAuth consumer 的設定，所以範例沒有設定
  scope；請在 consumer 開啟讀取帳號的權限。
- state、PKCE、`https` 端點與 token 類型的檢查和其他 provider 相同，這個型別沒有任何 option 能關掉檢查。`UsePkce` 與其他共用的
  options，見[所有 provider 共用的 Options](../guides/options.md)。

## 對應使用者

- `UserId` 要對應到 provider 不會再給其他帳號的 ID，不要用使用者名稱或 email，它們可能換人使用。`UserId` 是 null、空字串或
  空白時，登入會失敗並回報 `OAuth2Exception`。
- 選填欄位用 `TryGetProperty` 讀取。`GetProperty` 找不到欄位時擲出 `KeyNotFoundException`，它不會成為失敗結果，而是視為對應程式的
  錯誤直接往外拋。
- `GetString` 只能讀 JSON 字串與 null。數字 ID 請用 `GetInt64().ToString(CultureInfo.InvariantCulture)`。不要用
  `GetRawText()` 讀 ID：它會把 JSON 的 null 變成文字 `null`，不算空的，收到這種回應的人會共用同一個帳號。
- 多個登入可能同時呼叫 `MapUser` 與 `PrepareUserInfoRequest`，不要在裡面修改共用狀態。
- `PrepareUserInfoRequest` 不可以換掉請求的 URI，也不可以設定 `Host` 標頭，因為 access token 會送到沒檢查過的伺服器；這樣做時登入會擲出
  `InvalidOperationException`。固定的 query 請寫在 `UserInfoEndpoint`。不要傳入 `async` lambda：它在第一個
  `await` 之後的修改不會被檢查，也可能來不及生效。

## 桌面與主控台應用程式

`LoopbackOAuth2Client` 以搭配 PKCE 的公開 client 登入，不帶 client secret，所以 provider 必須接受公開 client，也要接受導回
`http://127.0.0.1`。provider 一定要 client secret 時，把 `RequiresClientSecret` 設為 true，client 就會送出。這樣 secret 會隨應用程式
散布，任何人都能取出，所以有自家後端的桌面應用程式應改為[經由後端登入](../guides/desktop.md#經由後端登入)。

## .NET MAUI 應用程式

provider 接受搭配 PKCE 的公開 client，也接受導回自訂 scheme 或應用程式的 `https` 網址時，`AppOAuth2Client` 就能登入。
`RequiresClientSecret` 為 true 時，它會以 `ArgumentException` 拒絕這組 options，因為應用程式無法保密 secret；請改為
[經由後端中轉登入](../guides/maui.md#經由後端中轉登入)。

## 以裝置代碼登入

provider 支援 RFC 8628 的 device authorization grant 時，設定 `DeviceAuthorizationEndpoint`，再以 `DeviceOAuth2Client` 登入。
見[在另一台裝置輸入代碼登入](../guides/device-flow.md)。只有設定 `RequiresClientSecret` 時才會送出 client secret，而且會送到裝置授權端點與 token 端點。

## 網頁應用程式

在 provider 登記回呼網址，設定 `ClientSecret`，再依 [ASP.NET Core](../guides/aspnetcore.md) 或
[ASP.NET（System.Web）](../guides/aspnet-system-web.md) 的說明設定。只要設定了 client secret，不論 `RequiresClientSecret`
是什麼，client 都會送出。

## 多家 provider

應用程式登入一家以上的 provider 時，如果 provider 的文件寫有 issuer，或在 `/.well-known/oauth-authorization-server`（RFC 8414）以 `issuer`
公布，請設定 `Issuer`；它一定會送出 `iss` 時，也設定 `RequireCallbackIssuer`。這能阻止惡意的 provider 取得另一家的授權碼。攻擊方式與仍擋不到的
情況，見[多家 provider](openid-connect.md#多家-provider)。

## Token 與使用者

- token 回應裡的 ID token 只會放進 `Token.IdToken`，不檢查，也不用來識別使用者。
- 函式庫不知道 provider 是否驗證過 email，所以除非 provider 的文件有說明，否則不要憑 email 把登入連結到既有帳號。
  見[識別使用者](../guides/identifying-users.md)。
- 需要另一次請求才能取得的值，例如 Bitbucket 帳號的 email，請在登入後用 access token 自己查詢。在 ASP.NET Core，使用結果之前先
  換掉其中的使用者：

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

## 撤銷 token

provider 支援 RFC 7009 時，設定 `RevocationEndpoint` 後即可呼叫 `RevokeTokenAsync`。provider 用的是自己的撤銷 API 時不支援，請自行呼叫。
見[撤銷 token](../guides/results-and-errors.md#撤銷-token)。

## 瀏覽器

provider 接受瀏覽器上以 PKCE 登入的公開 client、且允許跨來源呼叫 token 與使用者資訊端點時，`AppOAuth2Client` 搭配
`BrowserPopup.AuthenticateAsync` 就能登入。需要 client secret 的 provider 要有後端。見[瀏覽器上的 .NET](../guides/browser.md)。

## 限制

- token 請求依 RFC 6749：表單格式與標準參數名稱。要求 JSON、或把 `client_id` 改名的 provider 不支援；token 回應把 access token
  放在另一層物件裡的也不支援。
- 使用者資訊必須是一個 JSON 物件。使用者包在裡層物件沒有關係，`MapUser` 讀得到；回應是陣列時登入會失敗。
- scope 以空白分隔。provider 以逗號分隔時，把整串放在同一個元素：`Scopes = new[] { "read,profile" }`。

## 有後端的應用程式

有自家後端的應用程式由後端登入：網頁前端走網頁登入，桌面與行動應用程式經由後端中轉。見[有後端的應用程式](../guides/separate-back-end.md)。
