# 在另一台裝置輸入代碼登入

[English](../../en/guides/device-flow.md) | **繁體中文**

遠端主機上的終端機、容器或電視，沒有能導回應用程式的瀏覽器。這時可以用 device authorization grant
（[RFC 8628](https://www.rfc-editor.org/rfc/rfc8628)，也稱為 device flow）：應用程式顯示一組簡短的代碼，使用者在任何裝置的瀏覽器輸入，
應用程式就能取得 token。核心套件的 `DeviceOAuth2Client` 負責這個流程。

只在瀏覽器無法導回時使用。電腦上有瀏覽器的[桌面與主控台應用程式](desktop.md)請用 `LoopbackOAuth2Client`，
[.NET MAUI 應用程式](maui.md)請用 `AppOAuth2Client`；原因見[安全性](#安全性)。

## 登入

```csharp
using Polhem.OAuth2;

var options = new GitHubOAuth2Options { ClientId = "your-client-id" };
var client = new DeviceOAuth2Client(options);

AuthorizationResult result = await client.SignInAsync(code =>
{
    Console.WriteLine($"Open {code.VerificationUri} and enter the code {code.UserCode}.");
    return Task.CompletedTask;
}, cancellationToken);

if (result.IsSuccess)
    Console.WriteLine($"Signed in as {result.UserInfo.UserName}.");
else
    Console.WriteLine($"The sign-in failed: {result.Exception.Message}");
```

- 不需要 `RedirectUri`。其他設定與[所有 provider 共用的 Options](options.md) 相同。
- `AuthorizeAsync` 只回傳 token、不讀使用者，給只呼叫 API 的應用程式使用。
- `RefreshTokenAsync` 用 refresh token 取得新的 token，[`RevokeTokenAsync`](results-and-errors.md#撤銷-token) 則撤銷 token。
  也可以交給 [`TokenSession`](keeping-users-signed-in.md) 更新與保存。
- 一個 client 同時只能進行一次登入，第二次會擲出 `InvalidOperationException`。
- [OAuthConsole 範例](samples.md)以 `dotnet run -- GitHub --device` 示範這種登入。

## 顯示代碼

傳入的函式會收到 `DeviceCodeInfo`：

| 屬性 | 說明 |
|------|------|
| `UserCode` | 使用者要輸入的代碼。請照原樣顯示，有些 provider 區分大小寫 |
| `VerificationUri` | 要開啟的網址，一定是 `https`。它可能會變，不要寫死在應用程式裡 |
| `VerificationUriComplete` | 已帶有代碼的網址，可做成 QR code 或連結；provider 沒有提供時為 null |
| `ExpiresAt` | 代碼的到期時間 |

- 函式回傳的 task 完成後，client 才開始向 provider 詢問。所以代碼顯示出來就要完成，不要等到使用者關閉視窗。
- 不要預期函式會在呼叫端的執行緒上執行。有使用者介面的應用程式要自己切回 UI 執行緒，例如用 `Dispatcher.InvokeAsync` 或
  `MainThread.InvokeOnMainThreadAsync`。
- 使用 `VerificationUriComplete` 時，也要顯示 `UserCode`，讓使用者能與網頁上的代碼比對。

## 等待

client 依 provider 指定的間隔詢問（沒有指定時為 5 秒），provider 要求放慢時會放慢。連線中斷或伺服器錯誤不會結束登入：client 會繼續詢問，
但間隔逐漸拉長，最長一分鐘，直到代碼到期。應用程式在等待期間被系統暫停時（例如 iOS 上使用者切到瀏覽器），回來後會繼續；
如果那時代碼已到期，登入就結束。

所以 `SignInAsync` 最久可能等到代碼到期，常見的是 15 分鐘。請傳入 `CancellationToken`，並讓使用者能夠取消。自行傳入的 `HttpClient` 必須有
有限的 `Timeout`，因為永遠不結束的請求會讓等待卡住；
也請在它的 handler 設定 `AllowAutoRedirect = false`，避免轉址把機密的代碼帶到別處。

`TokenEndpoint` 設錯，而對方的回應不含 OAuth2 錯誤時，client 會當成暫時的失敗，直到代碼到期才結束。原因可以從 `TimeoutException` 的
inner exception 看到。

## 結果

| 結果的 `Exception` | 發生什麼事 |
|--------------------|------------|
| 有 `Error` 的 `OAuth2Exception` | 使用者拒絕（`access_denied`，Microsoft Entra ID 則是 `authorization_declined`），或 provider 拒絕這個 client |
| 沒有 `Error` 的 `OAuth2Exception` | provider 的回應無法使用，例如驗證網址不是 `https` |
| `TimeoutException` | 代碼到期。如果最後連不上 provider，inner exception 是最後一次失敗 |
| `OperationCanceledException` | `CancellationToken` 被取消，或你的函式擲出這個例外。兩者都不是時，是取得代碼或使用者的請求逾時 |
| `HttpRequestException`、`JsonException` | 無法取得代碼，或核准後讀不到使用者 |

你的函式擲出的其他例外會往外拋。見[結果、token 與錯誤](results-and-errors.md)。

## Provider

| Provider | 要登記什麼 | Client secret |
|----------|------------|---------------|
| [GitHub](../providers/github.md#以裝置代碼登入) | 開啟 Device Flow 的 GitHub App 或 OAuth App | 留空 |
| [Google](../providers/google.md#以裝置代碼登入) | 「TVs and Limited Input devices」類型的 OAuth client | 要設定 |
| [Microsoft Entra ID](../providers/microsoft-entra-id.md#以裝置代碼登入) | 允許公開用戶端流程的應用程式 | 留空 |
| [Auth0](../providers/auth0.md#以裝置代碼登入) | 開啟 Device Code grant 的 Native 應用程式 | 留空 |
| [Okta](../providers/okta.md#以裝置代碼登入) | 開啟 Device Authorization grant 的 Native 應用程式 | 留空 |
| [其他 OpenID Connect provider](../providers/openid-connect.md#以裝置代碼登入) | 公開 client；端點由 discovery 文件提供 | 不會送出 |
| [其他 OAuth2 provider](../providers/other-oauth2.md#以裝置代碼登入) | 公開 client；自行設定 `DeviceAuthorizationEndpoint` | 只有設定 `RequiresClientSecret` 時才送出 |

GitHub、Google 與 Microsoft Entra ID 已於 2026-12-28 實測。**Auth0 與 Okta 尚未實測**，它們的設定取自文件。測試結果與尚未測試的項目列在
[ADR-014](../../adr/adr-014-device-flow.zh-TW.md)。

Facebook 與 LINE 的 options 沒有裝置授權端點，所以 `DeviceOAuth2Client` 不接受，Apple 的 options 也一樣。Facebook 有自己的裝置登入流程，但不遵循 RFC 8628。替換內建 provider 的端點時（例如
GitHub Enterprise Server），也要替換 `DeviceAuthorizationEndpoint`：兩個端點在不同主機時，client 會拒絕這份 options。瀏覽器上的 .NET 不支援這個流程，請改用 [popup](browser.md)。

## 安全性

裝置登入由誰發起，token 就交給誰，而輸入代碼的使用者看不出對方是誰。攻擊者可以自己發起登入，編個理由把代碼傳給別人，再使用那個人的帳號。
函式庫無法防止這件事，有些組織因此封鎖這個流程。

- 只在使用者要求時才開始，不要在啟動時或登入過期時自動開始。
- 在畫面上說明代碼是給哪個應用程式用的，也不要用 email 或聊天訊息傳送代碼。
- 告訴使用者登入的是哪個帳號，因為輸入代碼的可能是別人。
- 有自家後端的應用程式，只要瀏覽器能導回，就[經由後端登入](separate-back-end.md)。
