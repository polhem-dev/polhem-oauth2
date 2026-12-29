# GitHub

[English](../../en/providers/github.md) | **繁體中文**

`GitHubOAuth2Options` 透過 GitHub App 或 OAuth App 以 GitHub 帳號登入，結果的 provider 名稱是 `GitHub`。

## Options

- `ClientId` 與 `RedirectUri` 為必填。`ClientSecret` 也要設定：GitHub 每次換 token 都要求 client secret，只有[以裝置代碼登入](#以裝置代碼登入)例外。所有 provider 共用的
  options，見[所有 provider 共用的 Options](../guides/options.md)。
- options 要求的 scope 為 `read:user user:email`。GitHub App 不看 scope，權限取自 App 的設定：請給它唯讀的
  Email addresses 權限，否則使用者不公開 email 時，使用者資訊裡就沒有 email。

## 桌面與主控台應用程式

| 後台登記 | 回呼網址 | port |
|----------|----------|------|
| GitHub App 或 OAuth App 的 callback URL，登記為 `http://127.0.0.1/callback` | `http://127.0.0.1:0/callback` | 任意 port 都被接受。host 必須一致：`localhost` 沒有導回 |

- 這個登記方式已於 2026-10-15 實測（[ADR-004](../../adr/adr-004-system-browser-loopback.zh-TW.md)）。
- `LoopbackOAuth2Client` 會把 client secret 送給 GitHub；不送的話，token 端點回應 `incorrect_client_credentials`。這個 secret
  會隨應用程式散布，所以有自家後端的桌面應用程式改為經由後端登入，見[經由後端登入](../guides/desktop.md#經由後端登入)。

## .NET MAUI 應用程式

應用程式經由後端中轉，或[以裝置代碼](#以裝置代碼登入)登入 GitHub，`AppOAuth2Client` 收到 `GitHubOAuth2Options` 時會擲出 `ArgumentException`。GitHub 有導回應用程式的自訂 scheme，但不帶 client secret 換 token 被拒，
而應用程式無法保密 client secret。見[.NET MAUI 應用程式](../guides/maui.md#經由後端中轉登入)，以及
[ADR-006](../../adr/adr-006-app-sign-in.zh-TW.md) 的實測。

## 以裝置代碼登入

在 GitHub App 或 OAuth App 的設定裡開啟 Device Flow，再以 `DeviceOAuth2Client` 登入。見[在另一台裝置輸入代碼登入](../guides/device-flow.md)。

- `ClientSecret` 請留空。GitHub 在這個流程不要求 client secret，刷新由此取得的 token 也不要求，所以應用程式不必帶著 secret 發佈。
  如果設定了就會送出。
- 沒有後端的應用程式（包括行動應用程式）可以這樣登入 GitHub，因為不需要 secret。
- 2026-12-28 以 GitHub App 實測：不帶 secret，登入與刷新都成功（[ADR-014](../../adr/adr-014-device-flow.zh-TW.md)）。OAuth App 尚未實測。

### 不帶 secret 時保持登入

不帶 client secret 時，refresh token 失效後 GitHub 回應 `incorrect_client_credentials`。`TokenSession` 不會把這個代碼當成登入失效，
因為在必須帶 client secret 的地方沒有帶，GitHub 也回應同一個代碼。請設定 `IsSignInRequired`，否則使用者每次請求都會得到錯誤，
卻不會被要求重新登入：

```csharp
var client = new DeviceOAuth2Client(new GitHubOAuth2Options { ClientId = "your-client-id" });
var session = new TokenSession(client.RefreshTokenAsync, store, new TokenSessionOptions
{
    IsSignInRequired = ex => ex.Error == "incorrect_client_credentials"
});
```

- 只有不送 client secret 的應用程式才這樣設定。會送 secret 的應用程式若設錯 secret，可能會讓所有使用者登出。
- 2026-12-29 以 GitHub App 實測：透過 session 更新兩次都成功，每次都換新的 refresh token；用過的與假的 refresh token 都得到這個代碼
  （[ADR-016](../../adr/adr-016-token-session.zh-TW.md)）。帶 client secret 時的回應尚未實測。
- 見[讓使用者保持登入](../guides/keeping-users-signed-in.md)。

## 網頁應用程式

在 GitHub App 或 OAuth App 的設定登記回呼網址，再依 [ASP.NET Core](../guides/aspnetcore.md) 或
[ASP.NET（System.Web）](../guides/aspnet-system-web.md) 的說明設定。

## Token 與使用者

- GitHub App 開啟使用者 token 到期時會發 refresh token，新建的 GitHub App 除非關閉，預設就是開啟。OAuth App 不發 refresh token。
- `UserId` 是數字帳號 ID，使用者改名後仍不變；login 則會變，還可能被其他帳號取走。
- 使用者不公開 email 時，函式庫會從 `/user/emails` 讀取主要且已驗證的 email；這個請求失敗時 `Email` 為 null，
  登入仍然成功。

## 錯誤

GitHub 的 token 端點有些錯誤以狀態碼 200 回傳，例如 `bad_verification_code`，一樣會成為 `OAuth2Exception`。
見[結果、token 與錯誤](../guides/results-and-errors.md)。

## 撤銷 token

GitHub 沒有 RFC 7009 的撤銷端點，所以 `RevokeTokenAsync` 擲出 `NotSupportedException`。有 client secret 的後端可以自行呼叫 GitHub 的
[REST API](https://docs.github.com/en/rest/apps/oauth-applications)，以 HTTP Basic 驗證，帳號是 client ID，密碼是 client secret：

- `DELETE /applications/{client_id}/token` 讓一個 token 失效。
- `DELETE /applications/{client_id}/grant` 移除使用者的授權，連同所有 token。

沒有 secret 的應用程式，請引導使用者到 GitHub 設定裡的 [Applications](https://github.com/settings/applications) 移除。

## 瀏覽器

GitHub 每次換 code 都要求 client secret，也沒有 implicit grant，所以瀏覽器應用程式要經由後端登入
（[ADR-012](../../adr/adr-012-browser-sign-in.zh-TW.md)）。

## 有後端的應用程式

有自家後端的應用程式由後端登入：網頁前端走網頁登入，桌面與行動應用程式經由後端中轉。見[有後端的應用程式](../guides/separate-back-end.md)。
