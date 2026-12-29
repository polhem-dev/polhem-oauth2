# 結果、token 與錯誤

[English](../../en/guides/results-and-errors.md) | **繁體中文**

登入不論成功或失敗，都會回傳 `AuthorizationResult`。本文說明結果包含什麼、如何更新與[撤銷](#撤銷-token) token，以及哪些錯誤會改為往外拋。

- 成功的結果有 `ProviderName`、`UserInfo` 與 `Token`；失敗的結果有 `Exception`。
- `LoopbackOAuth2Client`、`AppOAuth2Client` 與 `DeviceOAuth2Client` 的 `AuthorizeAsync` 改回傳 `TokenAuthorizationResult`：只有 token、沒有使用者，
  給只呼叫 API 的應用程式使用（[Google](../providers/google.md) 有範例）。
- `CallbackParameters` 是導回時 `code`、`state`、`error`、`error_description` 以外的參數，例如 Google 選擇器的
  `picked_file_ids`。`LoopbackOAuth2Client` 與 `AppOAuth2Client` 會填入；`OAuth2Client` 則留空，因為導回由應用程式自己讀取；
  `DeviceOAuth2Client` 沒有導回，所以也是空的。
- `Token` 帶著 access token，以及 provider 有回傳時的 refresh token、ID token、有效期限與 scope。
  用 client 的 `RefreshTokenAsync` 取得新的 token。有些 provider 每次都會發新的 refresh token，所以要保留最新一次回應裡的那個；
  在使用者裝置上執行的應用程式也可以交給 [`TokenSession`](keeping-users-signed-in.md) 更新與保存。
- provider 發不發 refresh token 取決於 provider 與請求；各 provider 文件的「Token 與使用者」一節說明何時會發：
  [Google](../providers/google.md#token-與使用者)、[Facebook](../providers/facebook.md#token-與使用者)、
  [LINE](../providers/line.md#token-與使用者)、[Microsoft Entra ID](../providers/microsoft-entra-id.md#token-與使用者)、
  [Auth0](../providers/auth0.md#token-與使用者)、[Okta](../providers/okta.md#token-與使用者)、
  [GitHub](../providers/github.md#token-與使用者)、[Sign in with Apple](../providers/apple.md#token-與使用者)、[其他 OpenID Connect provider](../providers/openid-connect.md#token-與使用者)。
- `Exception` 只收納登入預期會發生的失敗，例如 HTTP 請求失敗、state 不相符、provider 回傳錯誤。
  設定或程式錯誤（例如 client 名稱沒有註冊）會往外拋。`DeviceOAuth2Client` 的失敗（例如代碼到期時的 `TimeoutException`）列在
  [在另一台裝置輸入代碼登入](device-flow.md#結果)。見 [ADR-003](../../adr/adr-003-exception-semantics.zh-TW.md)。
- `OAuth2Exception` 的訊息說導回的 issuer 不是預期的值，或導回沒有說明 issuer 時，來自[多家 provider](../providers/openid-connect.md#多家-provider)
  的檢查。每次登入都發生時，請比對 `Issuer` 與 provider 的 discovery 文件的 `issuer`。
- provider 回傳的錯誤是 `OAuth2Exception`：`Error` 是錯誤代碼，例如 `access_denied`；`ErrorDescription` 是 provider 提供的說明。
  導回網址裡的錯誤，任何送連結給使用者的人都能設定，所以顯示前要先編碼。有些 provider 的 token 端點以自己的格式回報錯誤，
  一樣會成為 `OAuth2Exception`；[Facebook](../providers/facebook.md#錯誤) 與 [GitHub](../providers/github.md#錯誤) 的文件有說明。

## 撤銷 token

**以 Google 來說，撤銷一個 token 會移除使用者授予整個 Google Cloud 專案的所有權限。** 使用者在每一台裝置、以及同一個專案的其他 client，
都要重新授權。使用者只是登出某一台裝置時不要撤銷 token，刪除那台裝置保存的 token 即可，
[`TokenSession`](keeping-users-signed-in.md#登出) 的 `SignOutAsync` 就是這麼做。使用者解除連結帳號，或在你的應用程式
刪除帳號時，才需要撤銷。函式庫任何時候都不會自動撤銷 token。

`OAuth2Client`、`LoopbackOAuth2Client`、`AppOAuth2Client` 與 `DeviceOAuth2Client` 的 `RevokeTokenAsync` 會向 provider 撤銷 token（RFC 7009）：

```csharp
if (token.RefreshToken is { } refreshToken)
    await client.RevokeTokenAsync(refreshToken, TokenKind.RefreshToken);
else
    await client.RevokeTokenAsync(token.AccessToken, TokenKind.AccessToken);
```

如上例，有 refresh token 時就撤銷它。多數 provider 會連帶讓由它取得的 access token 失效，但有些 provider 會讓已發出的 access token
繼續有效到過期為止。Auth0 請省略 `else` 那一段：它的文件沒有說明送出 access token 會如何。

| Provider | 支援情況 |
|----------|----------|
| [Google](../providers/google.md#撤銷-token) | 兩種都可以，影響如上所述。在瀏覽器裡另有[限制](../providers/google.md#撤銷-token) |
| [LINE](../providers/line.md#撤銷-token) | 兩種都可以；只撤銷 access token 時，refresh token 仍然有效 |
| [Auth0](../providers/auth0.md#撤銷-token) | 只有 refresh token |
| [Okta](../providers/okta.md#撤銷-token) | 兩種都可以 |
| [Sign in with Apple](../providers/apple.md#撤銷-token) | 兩種都可以，要在後端進行 |
| [其他 OpenID Connect provider](../providers/openid-connect.md#撤銷-token) | discovery 文件列有撤銷端點時 |
| [其他 OAuth2 provider](../providers/other-oauth2.md#撤銷-token) | 有設定 `RevocationEndpoint` 時 |
| [GitHub](../providers/github.md#撤銷-token)、[Facebook](../providers/facebook.md#撤銷-token)、[Microsoft Entra ID](../providers/microsoft-entra-id.md#撤銷-token) | 不支援，擲出 `NotSupportedException`。它們各有自己的 API，可由你自行呼叫 |

這個方法沒有回傳值。provider 接受請求，或以 `invalid_token`（狀態碼 400 或成功的狀態碼）表示 token 早已失效時，就算完成；其他情況擲出例外：

| 例外 | 發生了什麼事 |
|------|--------------|
| `OAuth2Exception` | provider 回應其他錯誤代碼，即使狀態碼是成功。LINE 等 provider 對已失效的 token 也這樣回應，無法與設定錯誤區分 |
| `HttpRequestException` | 連不上 provider、回應中途中斷、回應 503，或回應沒有錯誤代碼。**token 可能還有效** |
| `OperationCanceledException` | 請求逾時或被取消。**token 可能已經撤銷** |
| `NotSupportedException` | options 沒有 `RevocationEndpoint` |
| `InvalidOperationException` | 內建 provider 的 token 端點換過了，`RevocationEndpoint` 卻沒有換，token 會送到別的主機 |

失敗的請求不會自動重送；以同一個 token 再呼叫一次是安全的。函式庫不會把 token 放進例外，但 `Error`（會出現在訊息裡）與
`ErrorDescription` 是 provider 提供的文字。

使用自己的 `HttpClient` 時，請在它的 handler 以 `AllowAutoRedirect = false` 關閉重新導向，否則 token 與 client secret 可能被送到
別的網址，而對方的回應也可能看似成功，實際上卻沒有撤銷。理由與測試過的項目見 [ADR-015](../../adr/adr-015-token-revocation.zh-TW.md)。
