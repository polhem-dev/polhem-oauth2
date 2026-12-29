# ADR-012：在瀏覽器裡執行的 .NET 登入

[English](adr-012-browser-sign-in.md) | **繁體中文**

## 狀態

已採納（2026-12-13）。已於 2026-12-13 在 [#66](https://github.com/polhem-dev/polhem-oauth2/pull/66)、
[#68](https://github.com/polhem-dev/polhem-oauth2/pull/68) 與
[#69](https://github.com/polhem-dev/polhem-oauth2/pull/69) 實作，隨 1.7.0 發佈。
本決策依據的實測記錄在「實測結果」。

## 背景

在瀏覽器裡以 WebAssembly 執行的 .NET 應用程式（例如 Avalonia.Browser 與 Blazor WebAssembly 應用程式）常以靜態檔部署，
沒有自己的後端。本函式庫能讓桌面、主控台與 .NET MAUI 應用程式直接登入，也能讓伺服器端的網頁應用程式登入，
但瀏覽器裡的前端沒有對應的做法。

微軟的驗證套件只涵蓋 Blazor WebAssembly
（[standalone Blazor WebAssembly with the Authentication library](https://learn.microsoft.com/aspnet/core/blazor/security/webassembly/standalone-with-authentication-library?view=aspnetcore-10.0)）：

- `Microsoft.AspNetCore.Components.WebAssembly.Authentication`（`AddOidcAuthentication`）對接 OpenID Connect 提供者，
  走授權碼流程加 PKCE，透過 Blazor 的路由以整頁導向登入。
- `Microsoft.Authentication.WebAssembly.Msal`（`AddMsalAuthentication`）給 Microsoft Entra ID 用，預設在 popup 裡登入。
- 兩者都綁在 Blazor 的元件與路由上，所以 Avalonia.Browser 應用程式用不了；沒有 OpenID Connect 的提供者也都不支援。

瀏覽器和本函式庫支援的其他平台不同：

- 沒有 loopback 監聽，也沒有系統瀏覽器工作階段，所以導回要落在應用程式自己來源上的頁面。
- 頁面裡沒有任何東西是機密，所以只有接受瀏覽器上的公開 client（不帶 client secret）、而且 token 端點允許跨來源請求的
  提供者，才能直接登入。
- 整頁導向會重新載入 .NET runtime，讓應用程式失去狀態，所以登入在 popup 裡進行。

## 決策

### 範圍

- 新套件 `Polhem.OAuth2.Wasm` 讓在瀏覽器裡以 WebAssembly 執行的 .NET 登入，對象是沒有後端的應用程式。
  有後端的應用程式由後端登入（ADR-011）。
- 以 Avalonia.Browser 與 Blazor WebAssembly 測試。其他 WebAssembly 上的 .NET 框架沒有測試，文件照實寫。
- Blazor WebAssembly 搭配標準 OpenID Connect 提供者時，文件先推薦微軟的套件，它和 Blazor 的授權機制整合。
  `Polhem.OAuth2.Wasm` 負責它不涵蓋的情況：其他框架、沒有 OpenID Connect 的提供者，以及 Google 的 access token（見下）。

### 設計

- 套件帶一個 JavaScript 模組和一個靜態的 callback 頁，讓 `Polhem.OAuth2` 本身不含 JavaScript。
  模組透過 `[JSImport]` 與 `[JSExport]` 呼叫，不依賴 Blazor。
- 它提供 `AppOAuth2Client`（ADR-006）的 `authenticate` 函式：在 popup 裡開授權網址，回傳 callback 頁收到的網址。
  換 code、PKCE、state 檢查與使用者資訊都留在 `AppOAuth2Client`，所以套件不另做 client 類別，接受的提供者 options
  也相同，OAuth2 與 OpenID Connect 都可以。`AppOAuth2Client` 繼續拒絕 Sign in with Apple 與 GitHub。
- popup 在使用者的點擊裡、任何 `await` 之前同步開啟：晚一點才開的 popup 會被擋（見「實測結果」）。
  沒有 refresh token 的提供者，access token 到期後由應用程式請使用者再點一次。
- callback 頁同時透過 `window.opener.postMessage` 與同來源的 `BroadcastChannel` 交回網址，應用程式採用先到的那個。
  實測的提供者頁面都沒有切斷 opener，但提供者的 `Cross-Origin-Opener-Policy` 可能切斷它。
- client 回傳 token、不保存，和其他平台一樣。存在哪裡由應用程式決定，因為瀏覽器裡每個位置都是在「保存多久」與
  「被指令碼讀到的風險」之間取捨。
  `TokenSession`（ADR-016）同樣把這個決定留給應用程式：沒有 store 時，token 只留在記憶體。

### `Polhem.OAuth2` 的變更

- 在瀏覽器上，共用的 `HttpClient` 改用能在瀏覽器執行的 handler，因為 `SocketsHttpHandler` 不行。
- 在瀏覽器上，請求不帶本函式庫的 `User-Agent` 標頭。實測的提供者在 Chrome 上接受了它（見「實測結果」），
  但它不是 CORS 的 safelisted 標頭，會讓每個 token 請求都需要 preflight，而提供者沒有義務允許。

### Google：token flow

Google 的 Web application client 不論有沒有 PKCE，都拒絕不帶 client secret 的換 code，但接受 `response_type=token`。
所以本函式庫在瀏覽器上支援 Google 給用戶端網頁應用程式的流程：

- 導回的 fragment 帶 access token，沒有 refresh token。到期後應用程式再要一次；使用者的授權還在時，
  Google 不會再要求同意，但可能請使用者選擇帳號。
- 授權請求不帶 `nonce`（Google 在這個流程拒絕它），也不帶 `access_type=offline`（沒有 refresh token 就沒有用處）。
- 這個流程只做授權：回傳 access token，不登入使用者，因為發給其他應用程式的 token 看起來一模一樣。它是
  `AppOAuth2Client.AuthorizeImplicitAsync`，獨立的方法而不是 Google 的設定，呼叫端一看就知道走的是哪個流程，
  其他 client 也不必檢查這個設定。
- OAuth 2.1 拿掉了這個流程，token 也會出現在網址的 fragment 裡。文件會寫明這兩點。

## 不在範圍內

- 呼叫提供者的 API，以及 Google 的檔案選擇器。
- 在背景保存或續期 token。1.9.0 起，`TokenSession` 會在有人要 token 時續期（ADR-016）。
- 有後端的應用程式：見 ADR-011。

## 影響

- 沒有後端的 Avalonia.Browser 應用程式（例如 Polhem MD 的網頁版）可以取得 Drive 用的 Google access token，
  也可以登入 Microsoft Entra ID。
- 在瀏覽器上使用 Google 的應用程式，每小時要請使用者再點一次，因為 Google 在瀏覽器上不發 refresh token。
- 每次換 code 都要 client secret 的提供者無法從瀏覽器登入，文件把它們列為需要後端。

## 實測結果

2026-12-13 在 macOS 的 Chrome 上實測。使用一個拋棄式的靜態頁面，從 `http://localhost:8765` 提供，自己組授權網址、
在 popup 裡開啟、以 `fetch` 呼叫各端點，不經過本函式庫：

| 項目 | Google，Web application client | Microsoft Entra ID，單頁應用程式平台 |
|------|--------------------------------|--------------------------------------|
| 重新導向 URI | `http://localhost:8765/callback.html` | `http://localhost:8765/callback.html` |
| 從瀏覽器讀 OpenID Connect discovery | 允許 | 允許 |
| 以 PKCE、不帶 client secret 換 code | 拒絕：`invalid_request`，「client_secret is missing.」。回應讀得到，所以 token 端點允許跨來源請求 | 接受：access token、refresh token 與 ID token |
| `response_type=token` | 接受：access token，`expires_in` 3598，沒有 refresh token。帶 `nonce` 時拒絕：「Parameter not allowed for this message type: nonce」 | 未測 |
| 從瀏覽器呼叫使用者資訊端點 | 允許 | 允許（`https://graph.microsoft.com/oidc/userinfo`） |
| 從瀏覽器呼叫 API | 允許（Drive `about`，`drive.file` scope） | 允許（Graph `/me`） |
| 不帶 client secret 續期 | — | 接受 |
| token 請求帶 `User-Agent` 標頭 | 未被拒絕 | 未被拒絕 |
| callback 頁的 `window.opener` | 存在 | 存在 |
| callback 執行前 `popup.closed` | 從未讀到 true | 從未讀到 true |

- 點擊 6 秒後（超出使用者啟用的時限）才開的 popup 被擋：`window.open` 回傳 null。
- 沒有確認 Chrome 是真的送出 `User-Agent` 標頭，還是把它丟掉。Firefox 與 Safari 沒有測試。
- Entra ID 的文件說，發給 `spa` 重新導向 URI 的 refresh token 壽命是 24 小時
  （[authorization code flow](https://learn.microsoft.com/entra/identity-platform/v2-oauth2-auth-code-flow)）；這個壽命沒有實測。

依提供者文件、未實測：

- Auth0 與 Okta 接受單頁應用程式以 PKCE、不帶 client secret 換 code。它們的跨來源設定（Auth0 的 allowed web origins、
  Okta 的 trusted origins）沒有確認。
- GitHub 每次換 code 都要 client secret（ADR-006 已實測），也不支援 implicit grant。
- Facebook 換 code 要 app secret，文件沒有提到 PKCE，但提供 `response_type=token`。
- LINE 的 token 端點即使用 PKCE 也要 client secret，而且只支援 `response_type=code`。
- Sign in with Apple 需要以私鑰簽出的 client secret（ADR-009）。
