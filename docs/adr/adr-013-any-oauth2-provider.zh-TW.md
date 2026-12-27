# ADR-013：以 options 與對應函式登入任何 OAuth2 provider

[English](adr-013-any-oauth2-provider.md) | **繁體中文**

## 狀態

已採納（2026-12-27），用於 1.8.0（[#95](https://github.com/polhem-dev/polhem-oauth2/issues/95)）。測試過的項目記錄在「測試結果」。

## 背景

常用的 provider 在函式庫裡有專用的 options，`OidcOAuth2Options` 則能登入任何遵循 OpenID Connect 的 provider（ADR-008）。只有
OAuth2 的 provider（例如 Bitbucket Cloud、Strava）卻無法登入：options 的基底只能在套件內衍生，`OAuth2Provider` 也是 internal。

本函式庫提供的是在每個平台上都能用的同一套登入，而不是一長串 provider。所以只內建常用的 provider，其他的由應用程式自己描述。

OpenID Connect 規定了使用者的標準 claim，OAuth2 沒有：每家 provider 有自己的端點與欄位名稱，有時連請求形式也不同。所以 OpenID
Connect provider 只要設定就能使用，OAuth2 provider 則需要應用程式提供一段程式碼。

## 決策

### 型別與命名

```
OAuth2OptionsBase（抽象，建構子為 private protected）
├─ OAuth2Options          任何 OAuth2 provider
├─ OidcOAuth2Options      任何 OpenID Connect provider
└─ GoogleOAuth2Options …  每個內建 provider 各一個型別
```

- 命名為 `<provider 或協定>OAuth2Options`，沒有前綴就是任何 OAuth2 provider，如同 ASP.NET Core 的 `OAuthOptions` 與
  `GoogleOptions`。不採用 `CustomOAuth2Options`，因為「custom」既不是 provider 也不是協定。
- 到 1.7 為止名為 `OAuth2Options` 的抽象型別，連同其成員改名為 `OAuth2OptionsBase`，原本接受它的公開方法改為接受
  `OAuth2OptionsBase`。這是破壞性變更，ADR-010 允許 minor 版本包含這類變更。
- 新成員不放在基底型別：`MapUser` 與 `ProviderName` 會因此出現在 Google 的 options 上，設了卻沒有作用。

### 用 options 與委派，不用繼承

- `OAuth2Options` 是 sealed。`MapUser`（`Func<JsonElement, UserInfo>`）負責對應使用者，`PrepareUserInfoRequest`
  （`Action<HttpRequestMessage>`）負責調整使用者資訊請求。
- `OAuth2Provider` 維持 internal。開放繼承會讓每個可覆寫的成員都成為公開承諾，覆寫也可能拿掉對 state、端點或 token 類型的檢查。

### 規則

1. **使用者 ID 不會是空的。** 對應函式回傳 null，或使用者的 ID 是 null、空字串或空白時，登入失敗並回報 `OAuth2Exception`。
   否則不同的人會共用同一個帳號。
2. **對應函式的錯誤往外拋。** 對應函式擲出的 `OAuth2Exception` 或 `JsonException` 依 ADR-003 成為失敗結果；其他例外（例如
   `KeyNotFoundException`）是應用程式的錯誤。
3. **請求的 URI 不變。** `PrepareUserInfoRequest` 換掉它或設定 `Host` 標頭時會擲出 `InvalidOperationException`，而且不送出請求，因為 access token
   會送到沒檢查過的伺服器。`async` lambda 在第一個 `await` 之後會避開這項檢查，文件說明不要使用。
4. **`RequiresClientSecret`** 讓 `LoopbackOAuth2Client` 送出 client secret，和 GitHub、LINE 的做法相同（ADR-004）；`AppOAuth2Client`
   則拒絕這組 options，因為行動應用程式與瀏覽器應用程式都無法保密 secret。
5. **一個名稱只對應一家 provider。** 內建 provider 的名稱會被拒絕；兩個 client 的 provider 名稱相同、provider 卻不同時，網頁套件也會
   拒絕。名稱的大小寫與前後空白不計。OAuth2 provider 以 token 端點代表。`OAuth2Options` 與 `OidcOAuth2Options` 的 client 一律不能同名，即使是同一家 provider，
   因為對應出來的 ID 不一定是 `sub` claim。
6. **ID token 只轉交。** 不檢查，也不用來識別使用者。有 ID token 的 provider 應該使用 `OidcOAuth2Options`。
7. **沒有設定就不送 scope。** `Scopes` 預設是空的，此時請求不帶 `scope` 參數。`AuthorizationParameters` 拒絕 `scope` 這個名稱，
   讓 `Scopes` 是唯一能設定它的地方。

## 不在範圍內

- 第二次請求的 hook，例如查詢 GitHub 未公開 email 的那一次：結果裡已有 access token，後端也可以在中轉保存之前，以
  `AuthorizationResult.Success` 換掉使用者。
- 不遵循 RFC 6749 的 token 請求：JSON 本文、改名的參數、巢狀的 token。
- scope 分隔字元的設定：以逗號分隔的清單放進 `Scopes` 的一個元素即可。

## 影響

- 應用程式用一個 options 物件就能加入一家 OAuth2 provider，並用在函式庫的每一種 client 上，只受 provider 自己的規則限制。
- 對應使用者是應用程式的責任。函式庫無從判斷對應的 ID 是否固定、email 是否驗證過；文件說明該注意什麼。
- 核心套件與網頁套件必須一起升級，因為方法簽章都變了。

## 測試結果

- 單元測試用 `OAuth2Options` 重做 GitHub 與 LINE 的主要流程，並與內建 provider 比對：授權網址、token 請求與使用者都相同，差別只有
  GitHub 查詢未公開 email 的第二次請求，以及取自 ID token 的 LINE email。
- 測試用的 fake provider 有純 OAuth2 模式：拒絕帶有 `scope` 參數的請求、不回傳 ID token，使用者資訊只接受 POST，並使用自己的欄位名稱。
  2026-12-27 在 iOS 27.0 模擬器與 Android 15 模擬器上，直連與經由後端中轉的登入都成功；在 Chromium、Firefox 與 WebKit 上，popup
  登入也成功。Mac Catalyst 上單元測試通過，但沒有執行登入；Windows 的裝置測試沒有執行。
- 2026-12-27 以同一個 GitLab.com application（非 confidential）與同一個帳號，透過 loopback client 分別用 `OidcOAuth2Options` 與
  `OAuth2Options` 登入。GitLab.com 兩者都支援，所以結果可以互相比對。`OAuth2Options` 只要求 `read_user` scope，沒有收到 ID token，
  並對應 `/api/v4/user` 的數字欄位 `id`。兩次登入都使用 PKCE、不帶 client secret、使用隨機 port，也都能更新 token。使用者 ID、名稱與
  email 都相同。
- 沒有實際登入過不支援 OpenID Connect 的 provider。文件裡 Bitbucket Cloud 的端點與欄位取自 Atlassian 的文件與 API 描述。
