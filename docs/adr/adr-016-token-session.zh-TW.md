# ADR-016：以獨立的 token session 讓使用者保持登入

[English](adr-016-token-session.md) | **繁體中文**

## 狀態

已採納（2026-12-28），用於 1.9.0（[#104](https://github.com/polhem-dev/polhem-oauth2/issues/104)）。測試過與尚未測試的項目記錄在「測試結果」。

## 背景

client 只回傳 token，不替應用程式保存。應用程式呼叫 API 的時間若比 access token 的效期長，就得自己保存 token、及時更新、讓並行的請求
共用同一次更新，還要分辨是連不上還是登入已失效。這些很容易寫錯，而且不容易發現：**GitHub 這類 provider 一發出新的 refresh token，
舊的就立刻作廢**，所以應用程式在不對的時間中斷，或同時更新兩次，使用者就被登出了。

## 決策

### 獨立的型別，更新以函式傳入

- `TokenSession` 保管一個 client 的一位使用者的 token。更新 token 的方式以函式傳入，通常是 `client.RefreshTokenAsync`，所以每一種 client、
  每一個 provider，甚至不是 OAuth2 的 token 來源都能使用。
- client 仍然沒有狀態。一個 client 可以服務多位使用者，把狀態放進去會混用他們的 token。
- session 拿到別的 client 的函式時，編譯器看不出來；就算讓各 client 實作共同介面也一樣。
- 不涵蓋網頁應用程式。伺服器要保管許多使用者的 token，還要在多台伺服器之間共用，需要分散式鎖與另一種設計。

### 同時只有一次更新，而且誰都不能取消

- 需要新 token 的呼叫端共用同一次更新。**呼叫端取消時，只結束它自己的等待。** provider 可能已經讓舊的 refresh token 作廢，
  所以更新一定會跑完並保存結果。
- 新的 token 先放進記憶體，再寫入 store，最後才交給呼叫端。
- 登入或登出會開始新的世代，舊世代的更新結果一律丟棄。否則登出之後才結束的更新會讓 token 復活。
- 回應沒有 refresh token 或 scope 時，沿用原本的。
- 更新結束時，不能覆蓋別的行程在這段時間做的變更，所以寫入新的 token 前會再讀一次 store。
  這時讀不了 store，或內容已損壞，仍會寫入，因為遺失新的 refresh token 後果更嚴重。
- 寫入失敗後，最新的 token 只在記憶體裡。在下次寫入成功之前，只有 store 裡出現另一次登入或較新版本的內容時才會放棄它。
  store 是空的不算，因為可能是那次寫入清空的；代價是這時別的行程登出可能不會被發現。
- token 在到期前 5 分鐘更新，但不會早於效期過半，否則效期 5 分鐘的 token 每次請求都會更新。
  沒有到期時間的 token 一直使用到 API 拒絕為止。
- 不讀取 `refresh_token_expires_in`，由 provider 判斷。代價是多一次請求，好處是不受裝置時鐘影響。

### 失敗

`GetAccessTokenAsync` 和更新一樣，不是回傳 token 就是擲出例外（ADR-003）。

| 情況 | 行為 | Token |
|------|------|-------|
| 沒有登入，或 access token 已過期且沒有 refresh token | `SignInRequiredException` | 過期的會刪除 |
| provider 拒絕 refresh token：`invalid_grant`，或 GitHub 的 `bad_refresh_token` | `SignInRequiredException`，並觸發 `Changed` | 刪除 |
| 連不上、逾時、伺服器錯誤，或回應不是 JSON | 舊的 access token 還有效就回傳它，10 秒內不再嘗試；過期後擲出原本的例外 | 保留 |
| 其他 OAuth2 錯誤，例如 `invalid_client` | 同上 | 保留，因為設定錯誤不該讓使用者登出 |
| store 沒有存成新的 token | 回傳新的 token，例外交給 `OnStoreError` | 記憶體是新的，store 是舊的 |
| 第一次就讀不了 store | store 的例外；下次呼叫會再讀 | 不變 |
| 更新前重讀 store 失敗 | 比照連不上，因為別的行程可能已用掉這個 refresh token | 保留 |

- 更新失敗後，不會再次回傳剛被 API 拒絕的 access token。
- 其他 provider 的錯誤代碼以 `IsSignInRequired` 補充。
- 不帶 client secret 時，GitHub 以 `incorrect_client_credentials` 拒絕 refresh token，而缺少必要的 secret 時也回應同一個代碼。
  session 不知道應用程式有沒有送 secret，所以不內建這個代碼，否則設錯 secret 可能會讓所有使用者登出。GitHub 的文件說明不帶 secret
  的應用程式要自行加上它。
- `SignInRequiredException` 繼承 `OAuth2Exception`，所以原本攔截後者的程式仍然有效。

### token 存在哪裡由應用程式決定

- `ITokenStore` 只讀取、寫入與刪除一段文字。函式庫不附實作：各平台的金鑰儲存區會變成要長期維護的相依，所以改在文件提供簡短的範例。
- 格式由函式庫決定，是帶有版本號的 JSON。其中的隨機識別碼在同一次登入更新 token 時維持不變，用來分辨是同一位使用者的新 token，
  還是別人重新登入。不存 ID token：它體積大、含有個人資料，更新時也用不到。
- 內容損壞或來自較新的版本時當作未登入，但不更動它，直到下次登入。應用程式退回舊版時，資料因此不會被毀掉。

### 多個行程

- 更新之前，以及 provider 拒絕 refresh token 之後，session 會重讀 store，採用別的行程寫入的 token。內容不見了，代表別的行程已登出。
  內容來自另一次登入時會觸發 `Changed`，因為可能已經換了使用者。
- **這只能縮短競爭的時間，不能消除。** 兩個行程在同一刻更新時，兩邊的登入仍可能都失效：被拒絕的那個會清空 store，
  另一個分不出這是不是登出，而登出後讓 token 復活更不應該。一邊登出、另一邊正在寫入時，
  token 也可能留在 store 裡。需要更強保證的應用程式要自己加鎖，或讓每個行程各自登入。

### handler 只把 token 送到指定的來源

- `TokenSessionHandler` 必須指定可以收到 token 的來源：scheme、主機與 port，而且只接受 `https`。請求送往其他來源時擲出例外，
  而不是不帶 token 送出，否則會變成原因不明的 401。
- 一律取代 `Authorization` 標頭。handler 外層的重試會送出同一個 request，無法分辨標頭是應用程式設的，還是上一次留下的。
- 收到 401 時更新 token，再送一次。第二次仍是 401 就回傳它，使用者維持登入，因為只有 token 端點能判斷登入是否失效。
  取得不到 1 分鐘的 token 不會更新，否則遇到一直回 401 的 API，每個請求都會更新一次。
- **被重新導向過的請求不會再送。** .NET 跟隨重新導向時會更改 request 的位址，再送一次就會把新的 token 送到對方指定的主機。
  handler 會比對送出前後的位址、方法與內容。
  在瀏覽器裡，.NET 不會回報重新導向，request 的位址也不變，所以請求會對 API 再送一次，瀏覽器在跳轉時同樣會移除 token。
- **一位使用者的請求，不會帶著下一位使用者的 token 送出。** 等待 token 期間或請求途中都可能換人登入：前者擲出
  `SignInRequiredException`，後者回傳那個 401。
- 內容能讀第二次時才會再送。handler 不會把 stream 複製到記憶體，而是更新 token 後回傳那個 401。
- 同步的 `HttpClient.Send` 會擲出 `NotSupportedException`，否則請求會不帶 token 送出。

### 登出

- `SignOutAsync` 刪除這台裝置上的 token，不撤銷（ADR-015）。
- `RevokeAndSignOutAsync` 先在本機登出，再撤銷，所以沒有連線時也能登出。它只撤銷自己結束的那次登入；
  和 `SignOutAsync` 一樣會清空 store，即使別的行程已在那裡重新登入。更新正在進行時，會等它結束並撤銷新的 token。撤銷失敗時，
  已經沒有 token 可以重試。

### 時間

應用程式可以用 `TokenSessionOptions.TimeProvider` 換上自己的時鐘來測試。.NET Framework 使用的 `netstandard2.0` 由套件
`Microsoft.Bcl.TimeProvider` 提供這個型別，是那裡新增的相依。

## 影響

- 應用程式只要一個 store 與兩個呼叫就能讓使用者保持登入，各平台的做法都相同。
- 帶著新 token 的回應在途中遺失，或行程在保存前結束時，使用者必須重新登入。用戶端無法避免。
- 更新的時間上限是 client 的 `HttpClient` 的逾時設定。設成無限時，呼叫端可能永遠等下去。
- API 因自己的理由回 401 時，handler 最多每分鐘多更新一次。

## 測試結果

- 單元測試涵蓋上表的每一列、取消、並行的呼叫端、更新途中登出與登入、兩個 session 共用一個 store、損壞與較新版本的內容，
  以及例外與 `ToString` 都不含 token。四種 client 與 `OAuth2Options` 都有測試。
- 重新導向以各平台預設的 handler 測試，分別導向其他主機與其他 port，導向後的主機回 200 與 401。**全都沒有把 token 帶過去**，
  更新後的新 token 也沒有到達那裡：

  | 環境 | 方式 |
  |------|------|
  | .NET 8、.NET 10、.NET Framework 4.8 | 單元測試，使用兩個本機 HTTPS 伺服器 |
  | Android、iOS、Mac Catalyst、Windows | 在裝置上跑同一組測試，並使用模擬的 provider |
  | Chromium、Firefox、WebKit | 從另一個來源使用模擬的 provider |

- 模擬的 provider 每次更新都發新的 token，並立刻讓舊的作廢。裝置與瀏覽器測試涵蓋更新、401 後重送與撤銷。
- 2026-12-29 以 GitHub App、不帶 client secret 實測：透過 session 更新兩次都成功，每次都換新的 refresh token，API 也接受新的 token。
  用過的與假的 refresh token 都得到 `incorrect_client_credentials`。
- 2026-12-29 以 Google 的裝置用 client 實測：透過 session 更新兩次都成功。回應都沒有 refresh token，session 沿用原本的，API 也接受新的 token。
- **尚未以真實 provider 測試：** 帶 client secret 時 GitHub 拒絕 refresh token 的代碼。
  GitHub 的更新文件沒有列出 `bad_refresh_token`。
