# ADR-018：執行期會變動的 client 向應用程式查詢，provider 變更後結束進行中的登入

[English](adr-018-client-source.md) | **繁體中文**

## 狀態

已採納（2027-01-01），用於 1.11.0（[#120](https://github.com/polhem-dev/polhem-oauth2/issues/120)）。測試過與尚未測試的項目記錄在「測試結果」。

## 背景

Polhem.OAuth2.AspNetCore 的 `OAuth2Manager` 原本只認得應用程式啟動時註冊的 client。由管理者設定 provider、並存在資料庫的應用程式，每次變更都要
重新啟動。

這種應用程式也需要可靠的識別。原本以 provider 名稱加上使用者 ID 識別，但管理者可以改名，也可以把同一個名稱給另一家 provider。ID token 的
issuer 與 subject 不會隨名稱改變，而中轉沒有回傳 issuer。

## 決策

### manager 在每次請求向來源查詢

- 應用程式實作 `IOAuth2ClientSource`，依 client 名稱回傳 options。manager 在登入開始時與回呼時各查一次，中間不保留任何東西。
- 沒有採用「由應用程式替換 manager 裡的 client」：有多台伺服器時，每一台都要在下一次回呼之前得知變更，而回呼屬於哪個 client，要解開 cookie
  才知道。
- 來源回傳 options 而不是 client，manager 才能與登入開始時的設定比對。
- **查詢是非同步的**，因為設定來自資料庫與 discovery 文件。所以開始登入的成員都有名稱以 `Async` 結尾的對應版本。原有的成員保留，只認得已註冊的
  client。
- 已註冊的 client 優先於來源，資料庫的一筆資料無法取代程式碼裡的 client。

### 登入不會換成另一家 provider 繼續

登入的 cookie 帶有一個雜湊值，內容是 options 的型別、client ID、授權、token 與使用者資訊端點，以及 issuer。回呼時與當下的 options 比對：

| 登入期間的變更 | 結果 |
|----------------|------|
| 沒有變更，或只改 client secret、scope、provider 名稱、回呼網址 | 登入繼續 |
| client ID、端點、issuer 或 options 型別不同 | 失敗，授權碼不會送出 |
| 來源已經沒有這個 client，或它的 options 無法使用 | 失敗，授權碼不會送出 |

- **不檢查的話，一家 provider 的授權碼會連同 code verifier 送到另一家的 token 端點。**
- 這些是 ADR-003 定義的失敗結果，因為管理者隨時可能造成。中轉的登入會帶著錯誤回到應用程式。沒有來源時，已註冊的 client 不見了仍屬於部署錯誤，
  會擲出例外。
- 已註冊的 client 也會檢查，它們的設定隨部署改變。舊版寫的 cookie 沒有雜湊值，這類 client 仍會接受。
- 來源的其他例外（例如連不上資料庫）會往外傳，因為只有應用程式知道它的意義。manager 會先記下中轉登入中等待的應用程式，所以仍能把失敗回傳給它。

### 使用者帶有 ID token 的 issuer 與 claim

- 只有函式庫把 issuer 與 options、subject 與使用者 ID 都比對過，才會設定 `UserInfo.Issuer`。**null 有明確的意義：沒有任何檢查可以替 issuer
  背書。** 網頁登入與中轉回傳相同的值。使用 `OAuth2Options` 時，由應用程式的對應函式決定。
- 它依賴 options。ID token 的簽章不檢查（ADR-008），所以能設定 token 端點與 issuer 的人，就能冒充該 issuer 的任何使用者。指南要求兩者都從
  discovery 文件取得。
- Google 的 issuer 有帶與不帶 `https://` 兩種寫法。`Issuer` 一律是帶的那種，同一位使用者才不會變成兩位。
- `UserInfo.IdTokenClaimsJson` 是 ID token 的內容，用來讀取 tenant 之類的 claim。
- `OidcOAuth2Options.RequireIdToken` 會拒絕沒有 ID token 的 token 回應；有使用者資訊端點的 provider 原本可以不給。預設關閉，因為有些
  provider 不會給。

## 影響

- 應用程式兌換中轉代碼時，不會再查詢來源。在這段時間內停用 provider、或把名稱改給另一家 provider 時，應用程式要自行檢查。
- 應用程式保存的 refresh token 也不檢查：`GetClientAsync` 回傳的是該名稱目前代表的 client。使用 token 之前，由應用程式比對 issuer。
- 來源裡兩個 client 共用一個 provider 名稱時不會被發現，因為 manager 一次只看到一個。使用來源的應用程式應以 `Issuer` 加 `UserId` 識別使用者。
- Polhem.OAuth2.AspNet（System.Web）沒有來源：它沒有中轉，也沒有應用程式提出需求。`UserInfo` 的新值在那裡一樣有。

## 測試結果

- 單元測試涵蓋執行期新增、替換與移除 client、每一項會結束登入的設定、更換 client secret，以及沒有 ID token 的回應；網頁登入與中轉都有。
- 2027-01-01 取得 Microsoft Entra ID 一個 tenant 的 discovery 文件，它的 issuer 等於帶 tenant ID 的 authority；單元測試以它的欄位登入。
- 2027-01-02 以真實的 Microsoft Entra ID tenant 的帳號登入成功：使用 `OidcOAuth2Options` 與 client secret，經由 client 來源與 ASP.NET Core 的中轉，
  並設定 `RequireIdToken`（[polhem-dev/polhem#892](https://github.com/polhem-dev/polhem/pull/892)）。`UserInfo.Issuer` 是該 tenant 的 issuer。
  應用程式執行中把 client secret 換成錯誤的值之後，下一次登入以 `invalid_client` 失敗。
- **尚未測試：** 以真實的 tenant 確認其他 tenant 的帳號會被拒絕。單元測試涵蓋 issuer 不同的 ID token。
