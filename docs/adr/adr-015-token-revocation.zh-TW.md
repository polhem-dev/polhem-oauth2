# ADR-015：只在應用程式要求時撤銷 token

[English](adr-015-token-revocation.md) | **繁體中文**

## 狀態

已採納（2026-12-28），用於 1.9.0（[#103](https://github.com/polhem-dev/polhem-oauth2/issues/103)）。測試過與尚未測試的項目記錄在「測試結果」。

## 背景

**撤銷一個 Google token，會移除使用者授予整個 Google Cloud 專案的所有權限。** 專案的每一個 client、每一台裝置都會失去存取權。所以
「撤銷 token」這個方法的影響，可能遠比名稱看起來大。

應用程式仍然需要它：使用者會解除連結或刪除帳號，而 Apple 要求應用程式這時撤銷使用者的 token（App Store 審查指南 5.1.1(v)）。
RFC 7009 定義了這種端點，但各 provider 的做法不同：

| Provider | 端點 |
|----------|------|
| Google、Sign in with Apple、Okta | RFC 7009。Apple 要求簽署的 client secret |
| Auth0 | RFC 7009，只能撤銷 refresh token |
| LINE | 自己的參數：以 `access_token` 取代 `token`。也接受 `refresh_token`，但文件沒有提到 |
| GitHub | REST API，以 HTTP Basic 驗證帶 client secret |
| Facebook | 以 Graph API 請求移除使用者的權限 |
| Microsoft Entra ID | 沒有。Microsoft Graph 的動作會讓該使用者在每個應用程式的 refresh token 失效 |

## 決策

### 只在要求時撤銷

- 函式庫的任何部分都不會自動撤銷 token，登出時不會，換新 token 時也不會。
- 文件把對 Google 的影響寫在最前面，並說明用途是解除連結與刪除帳號。

### 每種 client 都有同一個方法

- `OAuth2Client`、`LoopbackOAuth2Client`、`AppOAuth2Client` 與 `DeviceOAuth2Client` 都有 `RevokeTokenAsync(token, kind)`。
- token 的種類必填。它是標準請求的 `token_type_hint`，也決定 LINE 的參數名稱，並讓呼叫端想清楚要撤銷哪一個。文件建議撤銷 refresh token。
- client 的驗證方式與刷新時相同。公開 client 只在 provider 對公開 client 也要求時才送 client secret（ADR-004）。不讀取 discovery 文件的
  `revocation_endpoint_auth_methods_supported`，這是已知限制。

### 端點是選用的

- `OAuth2OptionsBase.RevocationEndpoint` 沿用裝置授權端點的規則（ADR-014）：預設為空字串、建立 client 時檢查、從 discovery 文件讀取，文件的值不合格時
  當作沒有。
- 沒有端點時擲出 `NotSupportedException`，與 Facebook 刷新時相同。
- 內建 provider 的 token 端點換到別的主機、撤銷端點卻沒有換時，擲出 `InvalidOperationException` 並且不送出任何東西，否則 token（可能還有
  client secret）會送到公開的 provider。client 仍可建立，因為 1.9 之前寫的 options 必須能繼續登入。

### 不支援 GitHub、Facebook 與 Microsoft Entra ID

- GitHub 的 API 需要 client secret，使用裝置代碼登入的應用程式正好沒有；它也要呼叫端選擇只撤銷一個 token，還是整個授權。有 secret 的後端
  用幾行程式就能自行呼叫。
- GitHub 的 `/credentials/revoke` 不需要 secret，但用途是通報外洩的憑證，而且會通知擁有者。
- Microsoft Graph 提供的動作會影響其他應用程式。

### 失敗

這個方法沒有結果型別（ADR-003），不是完成就是擲出例外。

| 情況 | 行為 |
|------|------|
| 狀態碼 200 到 299，沒有錯誤代碼 | 完成。RFC 7009 規定 token 早已失效時也回 200 |
| 狀態碼 200 到 299 或 400，且錯誤代碼是 `invalid_token` | 完成，因為目的已經達成。token 早已失效時 Google 會這樣回應。狀態碼不同時，這個代碼可能來自拒絕請求的閘道（RFC 6750） |
| 其他錯誤代碼，包括狀態碼 200 到 299 時 | `OAuth2Exception`。RFC 7009 沒有賦予成功回應的內容任何意義，但 token 可能還有效時，不能讓應用程式以為已經撤銷。LINE 的 `invalid_grant`、`invalid_request` 與 GitLab 的 `unauthorized_client` 可能是 token 失效，也可能是設定錯誤，所以不當作成功 |
| 連不上、回應中途中斷或過大、狀態碼 503，或不成功且沒有錯誤代碼 | `HttpRequestException`，token 可能還有效。503 不論內容為何都算這一類（RFC 7009 第 2.2.1 節） |
| 逾時或取消 | `OperationCanceledException`，token 可能已經撤銷 |

- 不自動重送。呼叫端才知道自己是否還有 token，以及再試一次有沒有意義。
- 函式庫不會把 token 放進例外，token 只出現在請求的本文。錯誤代碼與說明則是 provider 提供的文字。
- .NET for Android 以 `WebException` 回報連線中斷，這裡轉成 `HttpRequestException`，與 ADR-014 相同。

## 影響

- 不論 token 由哪一家支援的 provider 發出，應用程式都用同一個呼叫撤銷。
- 應用程式自己的 `HttpClient` 不應跟隨重新導向，否則 token 與 client secret 可能被送到別的網址，而對方的回應可能看似成功。
- 在瀏覽器裡，provider 可能已經撤銷 token，應用程式卻得到 `HttpRequestException`：瀏覽器會直接送出這種請求，除非 provider 允許，否則不讓網頁讀取
  回應。實測時 Google 允許，但它的文件說這個端點不支援跨來源請求。
- 端點設錯、對方卻回應 200 且沒有錯誤代碼時，看起來會像成功。RFC 7009 的回應沒有其他可供檢查的內容。
- 要刪除以 Apple 登入的帳號，後端需要登入時的 refresh token，所以登入時就要存下來。

## 測試結果

- 單元測試涵蓋各種 provider 與 client 的請求、上表的每一列，以及例外不含 token。
- 測試用的模擬 provider 在 Auth0、OpenID Connect 與 OAuth2 模式，以及以 LINE 的參數，都能撤銷 refresh token。裝置測試會確認 token 之後不能再刷新。
- 瀏覽器測試在 Chromium、Firefox 與 WebKit 從另一個來源撤銷 token。
- LINE 於 2026-12-28 實測：同一個使用者登入兩次，在 macOS 的 .NET 10 上使用 `LoopbackOAuth2Client`，並設定 client secret：

  | 撤銷的對象 | 結果 |
  |------------|------|
  | refresh token | 完成。access token（profile 端點回應 401）與 refresh token（`invalid_grant`）都不能再用，另一次登入不受影響 |
  | access token | 完成。access token 不能再用，refresh token 仍能取得新的 access token |
  | 再次撤銷同一個 refresh token | `OAuth2Exception`，代碼 `invalid_grant` |
  | 再次撤銷同一個 access token | 完成 |
  | 以任一種類送出不是 token 的文字 | `OAuth2Exception`，代碼 `invalid_request` |

  端點會送出 `Access-Control-Allow-Origin: *`，預檢請求的回應也有。沒有使用瀏覽器測試。
- Google 於 2026-12-28 以同樣的方式實測，使用一個使用者，以及為測試建立的專案裡的兩個桌面 client：

  | 撤銷的對象 | 結果 |
  |------------|------|
  | 第一個 client 的 refresh token | 完成。**兩個** client 的 access token（使用者資訊端點回應 401）與 refresh token（`invalid_grant`）都不能再用，立刻檢查與一分鐘後都是如此 |
  | 重新登入後的 access token | 完成。30 秒後，access token 與它的 refresh token 都不能再用 |
  | 再次撤銷同一個 refresh token，以及不是 token 的文字 | 完成 |

  端點會以請求的來源送出 `Access-Control-Allow-Origin`，預檢請求的回應也有。沒有使用瀏覽器測試。
- **尚未以真實 provider 測試：** Sign in with Apple、Auth0、Okta 與其他所有 provider。其中尚待確認的是 GitLab 是否接受沒有 secret 的 client。
