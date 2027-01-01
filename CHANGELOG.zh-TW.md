# 變更紀錄

[English](CHANGELOG.md) | **繁體中文**

Polhem.OAuth2、Polhem.OAuth2.AspNet、Polhem.OAuth2.AspNetCore 與 Polhem.OAuth2.Wasm 的重要變更，每個版本只列幾項重點。每個版本都連到
[`docs/zh-TW/changelogs/`](docs/zh-TW/changelogs/) 下的發佈說明，那裡完整描述每一項變更，並說明每項破壞性變更影響誰、
如何遷移。破壞性變更在這裡以 **破壞性：** 標示。格式依循 [Keep a Changelog](https://keepachangelog.com/zh-TW/1.1.0/)。

> **1.x 的 minor 版本可能含有破壞性變更**，在這裡以 **破壞性：** 標示，遷移步驟寫在該版的發佈說明。patch 版本不含破壞性變更。
> 從 2.0.0 起，版號依循[語意化版本](https://semver.org/lang/zh-TW/)。參照這些套件時，請使用限制在一個 minor 版本內的範圍，
> 例如 `[1.4,1.5)`，而不是 `1.*`。這項政策與它的理由見 [ADR-010](docs/adr/adr-010-breaking-changes-in-1-x-minors.zh-TW.md)。

## [1.11.0] - 2027-01-01

詳細內容：[docs/zh-TW/changelogs/1.11.0.md](docs/zh-TW/changelogs/1.11.0.md)

- `IOAuth2ClientSource` 在 ASP.NET Core 應用程式執行期提供 client，例如來自資料庫，新增、修改或移除 provider 都不必重新啟動（ADR-018）。
- 登入開始後，client 換了 client ID、端點或 issuer 時，登入會在送出授權碼之前失敗；`AddOAuth2Client` 的 client 也一樣。
- `UserInfo.Issuer` 與 `UserInfo.IdTokenClaimsJson` 回傳檢查過的 issuer 與 ID token 的 claim，經由後端中轉也有。
- `OidcOAuth2Options.RequireIdToken` 會讓沒有 ID token 的登入失敗。

## [1.10.0] - 2027-01-01

詳細內容與遷移步驟：[docs/zh-TW/changelogs/1.10.0.md](docs/zh-TW/changelogs/1.10.0.md)

- `OidcOAuth2Options` 與 `OAuth2Options` 的 client 會比對導回的 `iss` 參數（RFC 9207）與 `Issuer`，惡意的 provider 無法再取得另一家的授權碼（ADR-017）。
- 新增 `OAuth2Options.Issuer`；兩種型別的 `RequireCallbackIssuer` 會連沒有 `iss` 的導回也拒絕。
- ASP.NET Core 指南與 sample 示範以 cookie 讓使用者保持登入、保護頁面與登出，README 說明什麼情況適合用這個套件。
- **破壞性：** `Issuer` 與 provider 送出的值不完全相同，或 discovery 文件宣告支援 `iss`、導回卻沒有時，以 `OidcOAuth2Options` 登入會失敗。
- **破壞性：** 自行建立 `AuthorizationCallback` 的應用程式，在 provider 宣告支援 `iss` 時必須傳入它。
- **破壞性：** discovery 文件的 `authorization_response_iss_parameter_supported` 不是 `true` 或 `false` 時，`FromDiscoveryAsync` 會拒絕該文件。

## [1.9.0] - 2026-12-29

詳細內容：[docs/zh-TW/changelogs/1.9.0.md](docs/zh-TW/changelogs/1.9.0.md)

- `DeviceOAuth2Client` 讓使用者在另一台裝置輸入代碼登入（RFC 8628），給沒有瀏覽器的終端機、遠端主機或電視使用（ADR-014）。
- options 的 `DeviceAuthorizationEndpoint` 是這種登入的端點：Google、Microsoft Entra ID、Auth0、Okta 與 GitHub 已經設好，也會從 OpenID Connect 的 discovery 文件讀取。
- 每種會回傳 token 的 client 都有 `RevokeTokenAsync`，會向 provider 撤銷 token（RFC 7009）；以 Google 來說，這會移除使用者對整個專案的授權（ADR-015）。
- options 的 `RevocationEndpoint` 是撤銷端點：Google、LINE、Sign in with Apple、Auth0 與 Okta 已經設好，也會從 OpenID Connect 的 discovery 文件讀取。
- `TokenSession` 讓使用者保持登入：及時更新 token、透過應用程式的 `ITokenStore` 保存，並分辨是連不上還是登入已失效（ADR-016）。
- `TokenSessionHandler` 把 session 的 access token 加到 `HttpClient` 的請求，只送往應用程式指定的來源。

## [1.8.0] - 2026-12-28

詳細內容與遷移步驟：[docs/zh-TW/changelogs/1.8.0.md](docs/zh-TW/changelogs/1.8.0.md)

- `OAuth2Options` 可登入任何沒有 OpenID Connect 的 OAuth2 provider，例如 Bitbucket Cloud，並以一個函式對應它的使用者（ADR-013）。
- **破壞性：** 所有 options 型別的抽象基底由 `OAuth2Options` 改名為 `OAuth2OptionsBase`；請重新編譯，並一起升級核心與網頁套件。
- Polhem.OAuth2.Wasm：瀏覽器載入不了套件的 `popup.js` 之後，不必重新整理頁面就能再次登入，失敗那次的 popup 也會關閉。

## [1.7.1] - 2026-12-23

詳細內容：[docs/zh-TW/changelogs/1.7.1.md](docs/zh-TW/changelogs/1.7.1.md)

- 文件有了網站：<https://docs.polhem.dev/polhem-oauth2/zh-TW/>，提供搜尋與 API 參考。套件的 README 也連到這個網站。
- 套件的程式碼與 1.7.0 相同。

## [1.7.0] - 2026-12-13

詳細內容與遷移步驟：[docs/zh-TW/changelogs/1.7.0.md](docs/zh-TW/changelogs/1.7.0.md)

- 新套件 Polhem.OAuth2.Wasm：在瀏覽器裡以 WebAssembly 執行的 .NET（例如 Avalonia.Browser 與 Blazor WebAssembly）不需後端，透過 popup 登入（ADR-012）。
- `AppOAuth2Client.AuthorizeImplicitAsync` 以 implicit grant 取得 access token，給瀏覽器上的 Google 使用。
- Polhem.OAuth2 可在瀏覽器的 WebAssembly 上執行；netstandard2.0 版參照的 System.Text.Json 升到 10.0.16，修正 CVE-2026-128145。

## [1.6.0] - 2026-12-08

詳細內容與遷移步驟：[docs/zh-TW/changelogs/1.6.0.md](docs/zh-TW/changelogs/1.6.0.md)

- `OAuth2Options.AuthorizationParameters` 替授權請求加上參數，例如取得 Google refresh token 所需的 `access_type=offline`；函式庫自己設定的名稱會被拒絕。
- `LoopbackOAuth2Client.AuthorizeAsync` 與 `AppOAuth2Client.AuthorizeAsync` 只回 token、不讀使用者，給只呼叫 API 的應用程式使用。
- 結果的 `CallbackParameters` 保存導回時的其他參數，例如桌面版 Google 檔案選擇器的 `picked_file_ids`。

## [1.5.0] - 2026-11-05

詳細內容與遷移步驟：[docs/zh-TW/changelogs/1.5.0.md](docs/zh-TW/changelogs/1.5.0.md)

- 應用程式有後端時由後端登入，桌面應用程式也一樣（ADR-011）。
- `LoopbackRelayClient` 讓桌面與主控台應用程式經由自家 ASP.NET Core 後端的中轉登入。
- ASP.NET Core 的中轉接受 `127.0.0.1` 與 `[::1]` 的 loopback 應用程式回呼網址，不帶 port 登記時接受任意 port。
- **破壞性：** 移除 `OAuth2Client.GetUserInfoAsync(accessToken)` 與 `OAuth2Options.AcceptedClientIds`，改由後端登入。

## [1.4.0] - 2026-10-21

詳細內容與遷移步驟：[docs/zh-TW/changelogs/1.4.0.md](docs/zh-TW/changelogs/1.4.0.md)

- `GitHubOAuth2Options` 以 GitHub 登入，GitHub App 與 OAuth App 都可以。
- `OAuth2Client.GetUserInfoAsync(accessToken)` 先由 provider 確認 token 發給哪個 client，再回傳前端送來的 access token 所屬的使用者。
- `OidcOAuth2Options` 可以登入其他任何 OpenID Connect provider，端點可以手動設定，也可以從 discovery 文件讀取。
- `AppleOAuth2Options` 讓網頁應用程式以 Apple 登入，網頁套件的 manager 也接受它以 form POST 送回的回呼。
- **破壞性：** Google、Auth0、Okta 與 Microsoft Entra ID 會以 client 與使用者資訊檢查登入取得的 ID token。
- **破壞性：** OpenID Connect provider 的 `email_verified` claim 為 false 時，`UserInfo.Email` 是 null。
- 送往 provider 的請求會在 `User-Agent` 標明函式庫、向 token 端點要求 JSON，以狀態碼 200 回傳的 token 錯誤也會帶著 provider 的錯誤代碼。

## [1.3.0] - 2026-09-26

詳細內容與遷移步驟：[docs/zh-TW/changelogs/1.3.0.md](docs/zh-TW/changelogs/1.3.0.md)

- **破壞性：** token 回應指定 `Bearer` 以外的 token type 時，登入或 refresh 會失敗。
- **破壞性：** 未傳入 `HttpClient` 時使用的共用 `HttpClient` 不再跟隨轉址。
- Polhem.OAuth2 新增 net8.0 組建，其預設 `HttpClient` 會汰換連線池的連線並跟上 DNS 變更，與 .NET 10 相同。
- `OAuth2Options.ClientAuthentication` 可以把 client secret 放在 HTTP Basic 標頭送出。
- `AddOAuth2AppRelay` 可以從組態區段讀取設定，ASP.NET Core 的 `OAuth2Manager` 可以被繼承。
- 讀取回應內容時會遵守取消，網頁套件與 loopback client 的幾個登入失敗也已修正。

## [1.2.0] - 2026-09-25

詳細內容與遷移步驟：[docs/zh-TW/changelogs/1.2.0.md](docs/zh-TW/changelogs/1.2.0.md)

- **破壞性：** 後端中轉以 data protection 保護快取裡的資料，因此代碼不會被另一個版本的伺服器兌換。
- **破壞性：** 中轉會拒絕已不在清單裡的應用程式回呼網址，以及超過 10 分鐘的 `CodeLifetime`。
- **破壞性：** Facebook token 端點的錯誤改為 `OAuth2Exception`，不再是 `HttpRequestException`。
- `OAuth2Client.Create(options, httpClientFactory)` 與 `AddOAuth2ClientWithHttpClientFactory` 從 factory 取得每個 `HttpClient`，例如 `IHttpClientFactory`。
- 中轉登入可以不靠例外開始，也可以回傳網址而不導向：`TryRedirectToAppAuthorization` 與 `Create…Url` 系列方法。
- 授權端點自帶的 query 會被保留；每一家 OpenID Connect provider 的 `UserInfo.UserName` 都會退而使用名字與姓氏。

## [1.1.0] - 2026-09-19

詳細內容與遷移步驟：[docs/zh-TW/changelogs/1.1.0.md](docs/zh-TW/changelogs/1.1.0.md)

- `AppOAuth2Client` 讓 Android、iOS 與 Mac Catalyst 上的 .NET MAUI 應用程式登入。
- Polhem.OAuth2.AspNetCore 的後端中轉讓應用程式經由自己的後端登入，provider 的 token 留在後端。
- Polhem.OAuth2 的 net10.0 組建標示為 AOT 相容。
- Microsoft Entra ID provider 在個人 Microsoft 帳戶登入時也會填入 `UserName`。

## [1.0.0] - 2026-09-14

詳細內容與遷移步驟：[docs/zh-TW/changelogs/1.0.0.md](docs/zh-TW/changelogs/1.0.0.md)

- **破壞性：** Bee.OAuth2 改名為 Polhem.OAuth2：套件 ID、命名空間與目標框架都改變，桌面套件由 `LoopbackOAuth2Client` 取代。
- **破壞性：** provider 類別與 state 儲存型別不再公開，`AuthorizationResult` 與 `UserInfo` 改為 sealed 且唯讀。
- **破壞性：** 網頁套件把每次登入保存在受保護的 cookie，不再使用 session state，方法也改名。
- **破壞性：** PKCE 預設開啟，建立 client 時會檢查 options，端點必須使用 https，非預期的例外會往外拋。
- **破壞性：** 使用者資訊裡值為 JSON null 的欄位是 `null`，Microsoft Entra ID 的使用者識別碼改讀 `sub`。
- `LoopbackOAuth2Client` 讓桌面與主控台應用程式透過系統瀏覽器登入，每個 client 都會回傳 token，也可以更新 token。

[1.6.0]: https://github.com/polhem-dev/polhem-oauth2/releases/tag/v1.6.0
[1.5.0]: https://github.com/polhem-dev/polhem-oauth2/releases/tag/v1.5.0
[1.4.0]: https://github.com/polhem-dev/polhem-oauth2/releases/tag/v1.4.0
[1.3.0]: https://github.com/polhem-dev/polhem-oauth2/releases/tag/v1.3.0
[1.2.0]: https://github.com/polhem-dev/polhem-oauth2/releases/tag/v1.2.0
[1.1.0]: https://github.com/polhem-dev/polhem-oauth2/releases/tag/v1.1.0
[1.0.0]: https://github.com/polhem-dev/polhem-oauth2/releases/tag/v1.0.0
