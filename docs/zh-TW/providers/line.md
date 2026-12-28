# LINE

[English](../../en/providers/line.md) | **繁體中文**

`LineOAuth2Options` 透過 LINE Login channel 以 LINE 帳號登入，結果的 provider 名稱是 `LINE`。

## Options

`ClientId` 與 `RedirectUri` 為必填，桌面與網頁 client 另外設定 `ClientSecret`。所有 provider 共用的 options，
見[所有 provider 共用的 Options](../guides/options.md)。

## 桌面與主控台應用程式

| 後台登記 | 回呼網址 | port |
|----------|----------|------|
| LINE Login channel 的 Callback URL | `http://localhost:53682/callback` | 必須一致 |

- 這個登記方式已於 2026-09-14 實測（[ADR-004](../../adr/adr-004-system-browser-loopback.zh-TW.md)）。
- channel 要包含 Mobile app 類型。2026-09-26 的實測中，只有 Web app 類型的 channel 不帶 client secret 也能換 token，
  但沒有 secret 時拒絕 refresh，所以有設定 client secret 時，`LoopbackOAuth2Client` 會把它送給 LINE。

## .NET MAUI 應用程式

- iOS 與 Mac Catalyst 以回呼網址 `line3rdp.<bundle id>://auth` 直連登入，後台登記為 channel 的 iOS bundle ID。
- Android 經由後端中轉登入。LINE 拒絕導回 Android 應用程式（「Invalid redirect custom scheme」）。
- LINE 在所有測過的平台上，都拒絕一般的自訂 scheme。

見[.NET MAUI 應用程式](../guides/maui.md)，以及 [ADR-006](../../adr/adr-006-app-sign-in.zh-TW.md) 的實測。

## 網頁應用程式

把回呼網址登記為 channel 的 Callback URL，再依 [ASP.NET Core](../guides/aspnetcore.md) 或
[ASP.NET（System.Web）](../guides/aspnet-system-web.md) 的說明設定。一個 channel 可以登記兩個回呼網址，
同時服務桌面與網頁 client。

## Token 與使用者

- 2026-09-26 的實測中，LINE 有發 refresh token（[ADR-004](../../adr/adr-004-system-browser-loopback.zh-TW.md)）。
- `UserId` 在同一個 provider 底下的每個 channel 都相同。
- LINE 只在 ID token 裡提供 email，而且要 channel 有權限讀取、使用者也同意才會有。函式庫從 token 端點回傳的 ID token
  讀出 email，會檢查這個 token 是發給這個 client 的，但不檢查簽章。

## 撤銷 token

`RevokeTokenAsync` 以 LINE 自己的參數撤銷 token，與標準不同。見[撤銷 token](../guides/results-and-errors.md#撤銷-token)。

- 請撤銷 refresh token：LINE 會連帶讓它的 access token 失效。LINE 的文件只說明 access token，但它也接受 refresh token，函式庫以
  `refresh_token` 參數送出。
- 只撤銷 access token 時，refresh token 仍然有效，應用程式還能取得新的 access token。
- 同一個使用者在另一次登入取得的 token 不受影響。
- refresh token 早已撤銷時，LINE 回應 `invalid_grant`，所以會是 `OAuth2Exception`；access token 早已撤銷時則算完成。
- 只有 Web app 類型的 channel，這個請求也需要 client secret。
- LINE 允許對這個端點的跨來源請求。這是從回應標頭得知，沒有在瀏覽器裡實際試過。

以上於 2026-12-28 以桌面 client 實測（[ADR-015](../../adr/adr-015-token-revocation.zh-TW.md)）。

## 瀏覽器

LINE 的 token 端點即使搭配 PKCE 也要求 client secret，而且只支援 `response_type=code`，所以瀏覽器應用程式要經由後端登入
（[ADR-012](../../adr/adr-012-browser-sign-in.zh-TW.md)）。

## 有後端的應用程式

有自家後端的應用程式由後端登入：網頁前端走網頁登入，桌面與行動應用程式經由後端中轉。見[有後端的應用程式](../guides/separate-back-end.md)。
