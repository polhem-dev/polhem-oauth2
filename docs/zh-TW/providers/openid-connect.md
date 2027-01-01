# 其他 OpenID Connect provider

[English](../../en/providers/openid-connect.md) | **繁體中文**

`OidcOAuth2Options` 可以登入任何遵循 OpenID Connect 的 provider，例如 Keycloak、GitLab、AWS Cognito 或 Authentik。
各項檢查與實測過的 provider 記錄在 [ADR-008](../../adr/adr-008-generic-openid-connect-provider.zh-TW.md)。

## Options

在應用程式啟動時從 provider 的 discovery 文件讀一次端點，之後就和其他 options 一樣使用：

```csharp
var gitlab = await OidcOAuth2Options.FromDiscoveryAsync("https://gitlab.com");
gitlab.ProviderName = "GitLab";
gitlab.ClientId = "your-client-id";
gitlab.ClientSecret = "your-client-secret";
gitlab.RedirectUri = "https://localhost:7032/auth/callback";
builder.Services.AddOAuth2Client("GitLab", gitlab);
```

- `ProviderName` 必填。使用者以它加上 `UserId` 識別，而兩家 provider 可能把同一個使用者 ID 給不同的人，
  所以每家 provider 都要有自己的名稱，而且命名後不要再改。有專用 options 的 provider 名稱（例如 `Google`、`GitHub`）不論大小寫
  都會被拒絕；網頁套件也會拒絕同名、但 issuer 不同的第二個 client。
- discovery 文件的 `issuer` 必須等於傳入的 authority，結尾斜線除外。結果不會快取，所以不要每次登入都呼叫，
  而且只傳入應用程式信任的 authority。
- `Issuer` 會與 ID token 及導回比對，見[多家 provider](#多家-provider)。
- 端點與 `Issuer` 也可以手動設定。沒有使用者資訊端點的 provider 讓 `UserInfoEndpoint` 保持空白：使用者改從登入取得的
  ID token 讀取，這需要設定 `Issuer` 與 `openid` scope。
- 預設 scope 為 `openid profile email`，使用者名稱依序取 `name` claim、名與姓、`preferred_username`、`nickname`。
- `RequireIdToken` 會讓沒有 ID token 的登入失敗。應用程式使用 `UserInfo.Issuer` 時請設定它，見
  [Issuer 與 subject](../guides/identifying-users.md#issuer-與-subject)。
- 所有 provider 共用的 options，見[所有 provider 共用的 Options](../guides/options.md)。

## 桌面與主控台應用程式

`LoopbackOAuth2Client` 以公開 client 登入，不帶 client secret，所以 provider 必須接受搭配 PKCE 的公開 client。
Google 拒絕不送 client secret 的桌面 client；登入 Google 請用 [`GoogleOAuth2Options`](google.md)。

## .NET MAUI 應用程式

`AppOAuth2Client` 以 provider 為該 client 登記的自訂 scheme 登入。見[.NET MAUI 應用程式](../guides/maui.md)。

## 以裝置代碼登入

discovery 文件列有裝置授權端點時，`OidcOAuth2Options.FromDiscoveryAsync` 會讀取它，`DeviceOAuth2Client` 就能用它登入。
見[在另一台裝置輸入代碼登入](../guides/device-flow.md)。

- provider 必須允許公開 client 使用這個 grant，因為 client secret 不會送出。
- 文件裡的網址如果不是絕對的 `https` URI 或帶有 fragment，就當作沒有這個端點，其他 client 仍能登入。也可以自行設定
  `DeviceAuthorizationEndpoint`。
- ID token 的檢查與其他登入方式相同。

## 網頁應用程式

在 provider 登記回呼網址，再依 [ASP.NET Core](../guides/aspnetcore.md) 或
[ASP.NET（System.Web）](../guides/aspnet-system-web.md) 的說明設定。

應用程式登入一家以上的 provider 時，也請閱讀下一節。

## 多家 provider

惡意或被入侵的 provider 可以把使用者轉到你應用程式的另一家 provider，再讓那一家的授權碼送到它自己的 token 端點
（mix-up 攻擊，RFC 9700 第 4.4 節）。PKCE 擋不住，因為 code verifier 會和授權碼一起送出。網頁、桌面與行動應用程式都有這個問題。

導回以 `iss` 參數說明 issuer（RFC 9207）時，函式庫能擋下這種攻擊：送出授權碼之前先與 `Issuer` 比對，不同就讓登入失敗。

- **設定 `Issuer`**，或由 `FromDiscoveryAsync` 設定；沒有設定就不檢查。它必須與 provider 送出的值完全相同，包括結尾斜線。
- **`RequireCallbackIssuer`** 會連沒有 `iss` 的導回也拒絕。discovery 文件有 `authorization_response_iss_parameter_supported` 時，
  `FromDiscoveryAsync` 會設定它。provider 有送出但沒有宣告時，請自行設定；宣告了卻沒有送出時，請改回 `false`。
- Google 等內建 provider 不檢查，因為以 Google 登入取得的授權碼只會送給 Google。

仍有一種情況擋不到：另一家 provider 不送出 `iss`，導回因此沒有這個參數，而 `RequireCallbackIssuer` 又沒有開啟。所以 provider 允許時，
每個網頁 client 都要設定 client secret，因為惡意的 provider 不知道它；並且只加入信任的 provider。理由見
[ADR-017](../../adr/adr-017-callback-issuer.zh-TW.md)。

## Token 與使用者

`UserId` 是 `sub` claim。函式庫會檢查每次登入取得的 ID token：檢查 audience，設定了 `Issuer` 時也檢查 issuer。
見[識別使用者](../guides/identifying-users.md)。

## 撤銷 token

discovery 文件列有撤銷端點時，`OidcOAuth2Options.FromDiscoveryAsync` 會讀取它，`RevokeTokenAsync` 就能向它撤銷 token。
見[撤銷 token](../guides/results-and-errors.md#撤銷-token)。

- 文件裡的網址如果不是絕對的 `https` URI 或帶有 fragment，就當作沒有這個端點，client 仍能登入。也可以自行設定 `RevocationEndpoint`。
- client 的驗證方式與在 token 端點時相同。函式庫不讀取 `revocation_endpoint_auth_methods_supported`。
- `LoopbackOAuth2Client`、`AppOAuth2Client` 與 `DeviceOAuth2Client` 不送 client secret，所以 provider 必須接受公開 client。GitLab 是否接受尚未測試。

## 瀏覽器

provider 接受瀏覽器上以 PKCE 登入的 public client、且允許跨來源呼叫 token 與使用者資訊端點時，`AppOAuth2Client` 搭配
`BrowserPopup.AuthenticateAsync` 就能登入。以 `Polhem.OAuth2.Wasm` 的回呼頁作為回呼網址登記。provider 允許跨來源讀取
discovery 文件時，`OidcOAuth2Options.FromDiscoveryAsync` 在瀏覽器上也能讀取。見[瀏覽器上的 .NET](../guides/browser.md)。

## 有後端的應用程式

有自家後端的應用程式由後端登入：網頁前端走網頁登入，桌面與行動應用程式經由後端中轉。見[有後端的應用程式](../guides/separate-back-end.md)。
