# ADR-003：只有預期的 OAuth2 失敗會轉成失敗結果

[English](adr-003-exception-semantics.md) | **繁體中文**

## 狀態

已採納（2026-09-13）。2026-09-14 首發前修訂，涵蓋 `OAuth2Client` 與網頁登入的 cookie；2026-09-21 修訂，涵蓋 Facebook 的錯誤物件，以及 ADR-006 新增的 `AppOAuth2Client`；2026-10-15 修訂，涵蓋 GitHub 以狀態碼 200 回傳的 token 錯誤；同日再次修訂，涵蓋 ADR-007 新增的 `OAuth2Client.GetUserInfoAsync`；2026-10-20 修訂，涵蓋 ADR-008 的 ID token 檢查與 discovery，以及 Sign in with Apple（ADR-009）。2026-10-21 修訂：ID token 的失敗適用於每一個 OpenID Connect provider，自專用 provider 開始檢查 ID token 起即是如此。同日再修訂，涵蓋 ASP.NET Core 讀不了 body 的 POST 回呼。2026-11-05 依 ADR-011 修訂：移除 `OAuth2Client.GetUserInfoAsync(accessToken)`，新增 `LoopbackRelayClient`。2026-12-28 修訂，涵蓋 ADR-014 新增的 `DeviceOAuth2Client`、ADR-015 新增的 `RevokeTokenAsync`，以及 ADR-016 新增的 `TokenSession`。

## 背景

完成登入時會回傳 `AuthorizationResult`。Bee.OAuth2 會攔下所有例外，放進失敗結果回傳。
結果是程式或設定上的錯誤（例如 client 沒有註冊、在 HTTP 請求之外呼叫）看起來跟一般的登入失敗一模一樣，
需要修正的問題很容易被忽略。

## 決策

- 協定層級的失敗擲出 `OAuth2Exception`：
  - provider 回傳的錯誤，無論在導回網址或來自 token 端點，錯誤代碼放在 `Error`，說明放在 `ErrorDescription`。
    Facebook 的 token 端點回傳的是 Graph API 的錯誤物件，而不是 RFC 6749 第 5.2 節的字串：它的數字 `code` 放在 `Error`
    （沒有 code 時改用 `type`），`message` 放在 `ErrorDescription`。狀態碼 200、卻帶有錯誤的 token 回應也以同樣方式讀取：
    GitHub 的 token 端點就是這樣回報失敗，而 RFC 6749 的成功回應本來就沒有錯誤欄位；
  - state 不存在或不相符，以及缺少授權碼或 PKCE code verifier；
  - 導回的 issuer 與應用程式的 options 不同，或 options 要求必須有而導回沒有（ADR-017）；
  - 網頁登入在回呼之前，client 換了 provider，或已從 client 來源移除（ADR-018）；
  - token 回應裡沒有 access token，以及使用者資訊回應為空；
  - OpenID Connect provider（Google、Auth0、Okta、Microsoft Entra ID、Sign in with Apple 或 `OidcOAuth2Options`）讀不了登入取得的
    ID token、ID token 發給其他 client 或由其他 issuer 簽發、其 subject 與使用者資訊不同，
    以及 discovery 文件描述的 provider 無法使用（ADR-008）；
  - `AppleOAuth2Options` 的 token 回應沒有 ID token，以及建立 client 時已通過檢查的私鑰，平台卻無法用它簽署 client secret（ADR-009）。
- 完成登入時，只把登入預期會發生的失敗轉成失敗結果：
  - `OAuth2Client.CompleteAuthorizationAsync`：`OAuth2Exception`、`HttpRequestException`、請求逾時時的 `TaskCanceledException`，以及 `JsonException`。
  - ASP.NET 與 ASP.NET Core 的 manager 另外還有：沒有 cookie 對應到 state、登入太久以前開始，或（ASP.NET Core）POST 回呼的 form 超過限制、body 讀不了（例如超過請求大小上限或被截斷）時的 `OAuth2Exception`，
    以及 cookie 無法解密時的 `CryptographicException`。讀 body 時請求被中止，則與其他地方被中止的請求一樣擲出 `OperationCanceledException`。
  - `LoopbackOAuth2Client.SignInAsync` 另外還有：ADR-004 描述的失敗。
  - `AppOAuth2Client.SignInAsync` 另外還有：ADR-006 描述的失敗。
  - `DeviceOAuth2Client.SignInAsync` 另外還有：ADR-014 描述的失敗。
  - `LoopbackRelayClient.SignInAsync`：後端以錯誤導回或導回時沒有代碼時的 `OAuth2Exception`、逾時未收到導回時的
    `TimeoutException`，以及呼叫端取消時的 `OperationCanceledException`（ADR-011）。
- 呼叫端的取消，會從 `OAuth2Client` 與網頁 manager 以 `OperationCanceledException` 往外拋；ASP.NET Core 在請求中斷時也一樣。
  取消代表沒有人在等這個結果，而不是登入失敗。loopback client、應用程式 client 與裝置 client 則如 ADR-004、ADR-006 與 ADR-014 所述，把取消轉成失敗結果。
- 其他例外一律往外拋。設定或程式錯誤擲出 `InvalidOperationException`：client 名稱沒有註冊、登入 cookie 裡的 client 已不再註冊、
  沒有目前的 HTTP context。options 不合法時，在建立 client 時擲出 `ArgumentException`。
- `RefreshTokenAsync` 沒有結果型別：成功時回傳新的 token，失敗時擲出例外。`RevokeTokenAsync` 也沒有：成功時完成，失敗時擲出例外，見 ADR-015。
  `TokenSession.GetAccessTokenAsync` 回傳 token 或擲出例外：使用者必須重新登入時是繼承 `OAuth2Exception` 的 `SignInRequiredException`，
  其他情況是更新時的例外（ADR-016）。
- 例外訊息會帶 HTTP 狀態碼與 provider 的錯誤代碼，但不帶回應內容與錯誤說明，因為它們可能包含不該顯示給使用者的細節。

## 影響

- `AuthorizationResult.Exception` 只會是預期的失敗，應用程式可以直接告訴使用者，或當成一般事件記錄。
- 呼叫端要跟呼叫任何函式庫一樣，準備好處理其他例外。
- 導回網址裡的錯誤值來自 query string，任何送連結給使用者的人都能設定，所以應用程式顯示前要先編碼。
- `tests/Polhem.OAuth2.UnitTests/OAuth2ClientTests.cs` 涵蓋 state 不相符、導回帶錯誤、缺少授權碼或 code verifier、網路失敗、
  token 端點回傳錯誤、逾時時的失敗結果，以及取消往外拋。`OAuth2ProviderTests.cs` 涵蓋 token 回應與錯誤回應的讀取方式，
  `AspNetCoreOAuth2ManagerTests.cs` 與 `AspNetOAuth2ManagerTests.cs` 涵蓋 cookie 相關的失敗與設定錯誤。
