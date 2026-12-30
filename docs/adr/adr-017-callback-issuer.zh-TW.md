# ADR-017：只有應用程式自行設定的 provider 才檢查導回的 issuer

[English](adr-017-callback-issuer.md) | **繁體中文**

## 狀態

已採納（2026-12-29），用於 1.10.0（[#114](https://github.com/polhem-dev/polhem-oauth2/issues/114)）。測試過與尚未測試的項目記錄在「測試結果」。

## 背景

登入多家 provider 的應用程式可能遭遇 mix-up 攻擊（RFC 9700 第 4.4 節）：

1. 使用者選了 provider B，而 B 是惡意的，或已被入侵。
2. B 把使用者轉到 provider A，帶著應用程式在 A 的 client ID，以及在 B 那次登入的 state 與 PKCE challenge。
3. A 把授權碼送回應用程式。state 相符，所以應用程式把授權碼送到 B 的 token 端點。

**PKCE 擋不住這種攻擊。** B 把 challenge 原樣轉給 A，而應用程式會把 code verifier 連同授權碼一起送給 B。網頁應用程式還有它在 A 的
client secret，B 並不知道；桌面與行動應用程式則什麼都沒有。

RFC 9207 補上了這個缺口：provider 在導回的 `iss` 參數說出自己是誰，client 拿它與發起登入時的 provider 比對。第 2.4 節要求支援這個參數的
client 都要比對。ADR-008 當時把它列在範圍外。

## 決策

### 只有 OidcOAuth2Options 與 OAuth2Options 檢查

- 攻擊要成立，使用者選的那一家必須是惡意的，因為授權碼會送到它的 token 端點。**以 Google 登入取得的授權碼只會送給 Google**，在那裡檢查
  保護不了什麼。
- Google 與 GitHub 在這種攻擊裡是 provider A。它們有送出 `iss` 就夠了，比對的是 B 的 client。
- 檢查它們反而有代價。issuer 寫死在函式庫裡，provider 一改值，所有登入都會失敗，要等應用程式換上新版函式庫才會恢復。
- 就內建 provider 而言，這與 RFC 9207 第 2.4 節的字面要求不同。

### 規則

在 state 相符之後、回報 provider 的錯誤之前執行，授權碼流程與 implicit grant 都適用。

| options 的 `Issuer` | 導回的 `iss` | 結果 |
|---------------------|--------------|------|
| 有設定 | 相同 | 繼續登入 |
| 有設定 | 不同、空的或重複 | 失敗，導回帶有錯誤時也一樣 |
| 有設定 | 沒有，且設定了 `RequireCallbackIssuer` | 失敗；provider 的錯誤照原樣回報 |
| 有設定 | 沒有，且未設定 `RequireCallbackIssuer` | 繼續登入 |
| 空的 | 任何值 | 不檢查 |

- 以 ordinal 比對，結尾斜線也算：RFC 9207 要求簡單的字串比對。
- 失敗是 `OAuth2Exception`，不會送任何請求到 token 端點。訊息寫出預期的 issuer，但不寫收到的值，因為那是由送出導回的人決定的。
- 沒有 `iss` 的錯誤沒有授權碼需要保護，而且應用程式要能分辨使用者拒絕與登入失敗。
- **重複的 `iss` 視為不符**。其他參數重複時取第一個，網頁套件則當作沒有；但如果 provider 允許回呼網址帶額外的 query，攻擊者就能把
  預期的值放在真正的值前面。
- 沒有設定 issuer 的 options 不會拒絕帶有 `iss` 的導回。拒絕比較安全，但 provider 開始送出這個參數的那一天，登入就會失效。

### 由 discovery 文件決定是否必須有

- discovery 文件有 `authorization_response_iss_parameter_supported: true` 時，`FromDiscoveryAsync` 會設定 `RequireCallbackIssuer`。
  provider 宣告了卻沒有送出時，應用程式可以改回 `false`。
- 值不是布林值時，整份文件視為無效，與格式錯誤的清單相同（ADR-008），避免它讓檢查失效。

### 自行讀取導回的應用程式

`AuthorizationCallback` 多了一個接受 issuer 的建構式。原有的建構式保留，issuer 是 null，代表「沒有」；所以設定了
`RequireCallbackIssuer` 時，應用程式要傳入 issuer 才能登入。

## 影響

- **仍擋不到的情況：** provider A 沒有送出 `iss` 時（依 discovery 文件，LINE、Facebook、Apple 與 Microsoft Entra ID 都沒有宣告），只有 B 的
  client 設定了 `RequireCallbackIssuer` 才會發現。網頁應用程式另外還有它在 A 的 client secret。
- 這是 ADR-010 允許的破壞性變更：以前沒有東西會比對的錯誤 `Issuer`，現在會讓登入失敗。
- RFC 9700 的另一種防護是每家 provider 使用不同的回呼網址，仍由應用程式自行選擇。

## 測試結果

- 單元測試對兩種 options、讀取與不讀取使用者的流程，涵蓋表格的每一列，並確認失敗時沒有送出請求。其中一項重現整個攻擊。
- 模擬 provider 的 OpenID Connect 與 OAuth2 模式會送出 `iss`。OAuth2 模式要求必須有 `iss`，在 Chromium、Firefox 與 WebKit 上都登入成功。
- 2026-12-29 以 Keycloak 26.4 實測：`FromDiscoveryAsync` 設定了 `RequireCallbackIssuer`，以 `AppOAuth2Client` 登入成功，`iss` 等於文件的
  issuer。帶錯誤的導回也有這個參數。在 `Issuer` 加上結尾斜線後，登入失敗。
- 2026-12-29，Google（`https://accounts.google.com`）與 GitHub（`https://github.com/login/oauth`）的 discovery 文件都宣告支援這個參數，
  兩家登入成功的導回也都帶有 `iss`，值等於各自文件的 issuer。Google 的一次錯誤導回（`interaction_required`）則沒有，這也是沒有 `iss` 的錯誤要
  照原樣回報的原因。
- **尚未測試：** Android、iOS、Mac Catalyst 與 Windows 上的檢查，以及 GitHub 帶錯誤的導回。
