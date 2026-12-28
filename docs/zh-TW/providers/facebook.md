# Facebook

[English](../../en/providers/facebook.md) | **繁體中文**

`FacebookOAuth2Options` 透過 OAuth2 與 Facebook Login 以 Facebook 帳號登入，結果的 provider 名稱是 `Facebook`。

## Options

`ClientId` 與 `RedirectUri` 為必填，網頁應用程式另外設定 `ClientSecret`。所有 provider 共用的 options，
見[所有 provider 共用的 Options](../guides/options.md)。

## 桌面與主控台應用程式

| 後台登記 | 回呼網址 | port |
|----------|----------|------|
| Facebook Login 的 Valid OAuth Redirect URIs | `http://localhost:53682/callback` | 登記實際使用的 port |

- 這個登記方式已於 2026-09-14 實測（[ADR-004](../../adr/adr-004-system-browser-loopback.zh-TW.md)）。
- Facebook 拒絕 `127.0.0.1`，請改用 `localhost`。實測時 app 是開發模式還是上線模式，沒有記錄。
- ADR-004 與 ADR-006 的實測中 Facebook 接受不帶 client secret 的 PKCE，但官方文件沒有寫。

## .NET MAUI 應用程式

- 應用程式在 iOS、Mac Catalyst 與 Android 上以回呼網址 `fb<app id>://authorize` 直連登入，後台登記為填了 bundle ID 的
  iOS 平台；實測時不需要登記 Android 平台。
- Facebook 導回這個網址時多一個結尾斜線，函式庫會在 token 請求補上這個斜線。
- Facebook 在所有測過的平台上，都拒絕一般的自訂 scheme。

見[.NET MAUI 應用程式](../guides/maui.md)，以及 [ADR-006](../../adr/adr-006-app-sign-in.zh-TW.md) 的實測。

## 網頁應用程式

在 Valid OAuth Redirect URIs 登記回呼網址，再依 [ASP.NET Core](../guides/aspnetcore.md) 或
[ASP.NET（System.Web）](../guides/aspnet-system-web.md) 的說明設定。

## Token 與使用者

- 2026-09-26 的實測中，Facebook 沒有發 refresh token（[ADR-004](../../adr/adr-004-system-browser-loopback.zh-TW.md)）。
- 使用者登入的每個 app，`UserId` 都不同。

## 錯誤

Facebook 的 token 端點回傳的是 Graph API 的錯誤，而不是 OAuth2 錯誤：`OAuth2Exception.Error` 是它的數字代碼，
例如 `100`；`ErrorDescription` 是它的訊息。見[結果、token 與錯誤](../guides/results-and-errors.md)。

## 撤銷 token

Facebook 沒有 RFC 7009 的撤銷端點，所以 `RevokeTokenAsync` 擲出 `NotSupportedException`。請自行呼叫 Graph API：以使用者的 access token 呼叫
`DELETE /{user-id}/permissions` 會移除登入授權，該使用者的 access token 也會失效
（[Facebook 的文件](https://developers.facebook.com/docs/facebook-login/guides/permissions/request-revoke)）。

## 瀏覽器

Facebook 換 code 要求 app secret，所以瀏覽器應用程式要經由後端登入。Facebook 的文件也提供 `response_type=token`，
`AppOAuth2Client.AuthorizeImplicitAsync` 送出的正是它，但沒有對 Facebook 實測過（[ADR-012](../../adr/adr-012-browser-sign-in.zh-TW.md)）。

## 有後端的應用程式

有自家後端的應用程式由後端登入：網頁前端走網頁登入，桌面與行動應用程式經由後端中轉。見[有後端的應用程式](../guides/separate-back-end.md)。
