# ADR-014：以獨立的 client 用裝置代碼登入

[English](adr-014-device-flow.md) | **繁體中文**

## 狀態

已採納（2026-12-28），用於 1.9.0（[#102](https://github.com/polhem-dev/polhem-oauth2/issues/102)）。測試過與尚未測試的項目記錄在「測試結果」。

## 背景

`LoopbackOAuth2Client` 需要同一台電腦上的瀏覽器，`AppOAuth2Client` 需要能導回應用程式。遠端主機上的終端機、容器或電視兩者都沒有。
RFC 8628（device authorization grant）就是為此設計：應用程式顯示代碼，使用者在任何裝置的瀏覽器輸入，應用程式則輪詢 token 端點。

它也適用於行動裝置上的 GitHub。GitHub 不接受沒有 client secret 的換 token 請求（ADR-006），但這個流程不要求 secret。Polhem MD 就是以
自己寫的程式這樣登入 GitHub。

## 決策

### 獨立的 client

- `DeviceOAuth2Client` 與其他公開 client 一樣，有 `SignInAsync`、`AuthorizeAsync` 與 `RefreshTokenAsync`。沒有採用在 `LoopbackOAuth2Client`
  上加方法的做法，因為它必須有回呼網址，而這個流程沒有。
- 應用程式傳入一個函式來接收代碼，而不是分成「開始」與「等待」兩個方法。這樣機密的 `device_code` 不會離開函式庫，而且一次呼叫對應
  一個結果。
- 它是公開 client。只有 provider 對公開 client 也要求 client secret 時才送出（Google、有設定 secret 的 GitHub，或設定了 `RequiresClientSecret`），與
  `LoopbackOAuth2Client` 相同。對這類 provider，裝置授權端點也會收到 secret，這是 RFC 8628 第 3.1 節的要求。

### 端點是選用的

- `OAuth2OptionsBase.DeviceAuthorizationEndpoint` 預設為空字串，代表 provider 不支援這個流程。Google、Microsoft Entra ID、Auth0、Okta 與
  GitHub 已經設好。
- 有設定時，建立 client 時的檢查與其他端點相同。`OidcOAuth2Options.FromDiscoveryAsync` 遇到不合格的值則當作沒有，因為原本能登入的
  provider，不應該因為一個登入用不到的端點而開始失敗。
- 內建 provider 的 token 端點與裝置授權端點在不同主機時，`DeviceOAuth2Client` 會拒絕這份 options。例如 1.9 之前為 GitHub Enterprise Server 寫的
  options 只替換了其他端點，會把它的 client secret 送到 github.com。

### 輪詢

- 每次請求之前都先等待一個間隔，第一次也是。間隔缺少、為零或無法讀取時用 5 秒。收到 `slow_down` 時加 5 秒；回應附的間隔較長時改用它。
- 依錯誤代碼判斷，不看狀態碼：各 provider 以 200、400、403 或 428 回覆等待中的登入。
- 連線中斷、逾時、不是 JSON 的回應與伺服器錯誤都不會結束登入。這時每次等待加倍，最長一分鐘，且不短於間隔，直到 provider 再次回應。
- 無法讀取的回應不再依狀態碼區分，所以 token 端點設錯時會輪詢到代碼到期。client 不認得的錯誤代碼會結束登入，狀態碼是 429 時也一樣。
- 代碼是否到期由時鐘判斷，不是把等待時間相加，因為使用者在瀏覽器時應用程式可能被暫停。到期後不再送出請求，所以時鐘往前調整超過代碼的效期時，
  登入會結束。
- 時間來源是內部型別。`TimeProvider` 在 .NET Standard 2.0 上需要新的相依套件，而應用程式沒有替換這裡時鐘的需要。

### 失敗

以下轉成失敗結果，其他例外往外拋（ADR-003）：

| 原因 | 例外 |
|------|------|
| 使用者拒絕，或 provider 回傳其他會結束登入的錯誤 | `OAuth2Exception`，帶 provider 的代碼：`access_denied`，Microsoft Entra ID 則是 `authorization_declined` |
| 回應缺少必要的值、驗證網址不是 `https`，或 ID token 未通過 ADR-008 的檢查 | `OAuth2Exception` |
| 代碼到期（依時鐘判斷，或收到 `expired_token`） | `TimeoutException`，inner exception 是最後一次失敗 |
| 呼叫端取消 | `OperationCanceledException` |
| 無法取得代碼，或核准後讀不到使用者 | 與 `OAuth2Client.CompleteAuthorizationAsync` 相同 |

### 釣魚

攻擊者可以自己發起登入，再說服使用者輸入代碼（RFC 8628 第 5.4 節）。函式庫沒有任何檢查能把它與真正的登入分開，所以只能做到：

- 文件把使用導回的 client 放在前面，並說明只在使用者要求時才開始這個流程。
- 驗證網址必須是 `https`，因為應用程式很可能會開啟它。不合格的 `verification_uri_complete` 會被捨棄。
- 含有控制字元的使用者代碼會被拒絕，因為終端機會執行它。
- 函式庫不開啟瀏覽器，也不複製代碼。

## 不在範圍內

- 瀏覽器上的 .NET。大多數 provider 拒絕來自其他來源的請求，而那裡可以用 popup 登入（ADR-012）。
- Facebook 的裝置登入流程，因為它不遵循 RFC 8628。
- 繪製 QR code。`VerificationUriComplete` 就是 QR code 的內容。

## 影響

- 終端機、遠端與電視應用程式，可以登入任何有這個端點的 provider；沒有後端的應用程式也能登入 GitHub，不必帶著 secret 發佈。
- 登入最久可能等到代碼到期，所以應用程式要讓使用者能夠取消。
- 應用程式自行傳入的 `HttpClient` 必須有有限的逾時。永遠不結束的請求，會讓 client 發現不了代碼已到期。

## 測試結果

- 單元測試使用自己的時鐘，涵蓋間隔、退避、暫停後的到期判斷，以及上表的每一列。
- 測試用的假 provider 在 Auth0、OpenID Connect、OAuth2 與 GitHub 模式下都支援這個流程，並模擬等待、`slow_down`、拒絕、到期、連線中斷與
  伺服器錯誤。2026-12-28 在 iOS 27.0 模擬器與 Android 15 模擬器上，這些登入都成功。
- 在同一個 iOS 模擬器上，把登入中的應用程式切到背景，請求隨即停止。期間被核准的登入，在回到前景後的第一次請求就完成；期間代碼到期的登入，
  回來時以 `TimeoutException` 結束。這是手動驗證，不在自動測試內。
- 2026-12-28 試著把 Polhem MD 自己的 GitHub device flow 換成 `DeviceOAuth2Client`（沒有合併）。它的 GitHub 測試都通過，其中一項原本替換時鐘的
  測試，改為量測請求之間的時間。
- 2026-12-28 在 macOS 的 .NET 10 上，以 `DeviceOAuth2Client` 登入三個真實的 provider：

| Provider | 結果 |
|----------|------|
| GitHub，使用者 token 會到期的 GitHub App | 不帶 client secret，登入與刷新都成功。刷新會回傳新的 refresh token |
| Google，「TVs and Limited Input devices」類型的 client | 帶 client secret，登入與刷新都成功，裝置授權端點也接受 secret。Google 回傳 ID token，而且不帶 `access_type=offline` 也回傳 refresh token。不帶 secret 時仍會核發代碼，但第一次輪詢就以 `invalid_request` 拒絕 |
| Microsoft Entra ID，`common` tenant，不帶 client secret | 個人帳號登入與刷新成功；公司帳號登入成功。兩者都收到 ID token。拒絕時回傳 `authorization_declined` |

- **沒有以真實的 provider 測試的項目：** Microsoft Entra ID 公司帳號的刷新、在 GitHub 與 Google 拒絕登入、GitHub 的 OAuth App，以及 Auth0 與 Okta 的全部。
