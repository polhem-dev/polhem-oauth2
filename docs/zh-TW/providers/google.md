# Google

[English](../../en/providers/google.md) | **繁體中文**

`GoogleOAuth2Options` 透過 OpenID Connect 以 Google 帳號登入，結果的 provider 名稱是 `Google`。
Google 的桌面、Web、iOS 與 Android client 分開登記，各自是 Google Cloud console 裡一個對應類型的 OAuth client。

## Options

- `ClientId` 與 `RedirectUri` 為必填，桌面與網頁 client 另外設定 `ClientSecret`。所有 provider 共用的 options，
  見[所有 provider 共用的 Options](../guides/options.md)。
- 函式庫會檢查每次登入取得的 ID token：它必須由 `https://accounts.google.com` 或 `accounts.google.com` 發給 `ClientId`，
  而且與使用者資訊是同一個使用者（[ADR-008](../../adr/adr-008-generic-openid-connect-provider.zh-TW.md)）。

## 桌面與主控台應用程式

| 應用程式類型 | 回呼網址 | port |
|--------------|----------|------|
| Desktop app | `http://127.0.0.1:0/callback` | 任意 port 都被接受 |

- 這個登記方式已於 2026-09-14 實測（[ADR-004](../../adr/adr-004-system-browser-loopback.zh-TW.md)）。
- 實測的 client 有登記回呼網址。Google 的文件對 Desktop app 是否需要登記說法不一，並把 client secret 列為已安裝應用程式的
  選填參數。
- `LoopbackOAuth2Client` 會把 client secret 送給 Google，因為 2026-09-26 的實測中，Google 的 token 端點拒絕了 Desktop app
  client 不帶 secret 的授權碼。基於同樣理由，桌面應用程式要用 `GoogleOAuth2Options`，而不是
  [`OidcOAuth2Options`](openid-connect.md)，後者在桌面應用程式不送 secret。

## .NET MAUI 應用程式

- iOS 與 Mac Catalyst 以填了 bundle ID 的 iOS client 直連登入。回呼網址是
  `com.googleusercontent.apps.<client id>:/oauthredirect`，或與 bundle ID 相同的自訂 scheme，而且不需要 client secret：
  Google 依 client 類型決定。
- Android 經由後端中轉登入。Android client 拒絕導回自訂 scheme（「Custom URI scheme is not enabled for your Android
  client」），而 Google 的[原生應用程式指南](https://developers.google.com/identity/protocols/oauth2/native-app)也不再讓
  Android client 使用 loopback 回呼，所以導回無法回到應用程式。沒有後端的 Android 應用程式改用別的方式取得 access token：
  見[沒有後端的應用程式](#沒有後端的應用程式)。

見[.NET MAUI 應用程式](../guides/maui.md)，以及 [ADR-006](../../adr/adr-006-app-sign-in.zh-TW.md) 的實測。

## 以裝置代碼登入

請登記「TVs and Limited Input devices」類型的 OAuth client，設定它的 client ID 與 client secret，再以 `DeviceOAuth2Client` 登入。
見[在另一台裝置輸入代碼登入](../guides/device-flow.md)。

- 一定要設定 client secret。沒有設定時 Google 仍會核發代碼，但登入隨後會以 `invalid_request` 失敗。
- Google 會回傳 ID token，而且不帶 `access_type=offline` 也會回傳 refresh token。
- Google 只允許這類 client 使用部分 scope，包括 `openid`、`email`、`profile` 與 `https://www.googleapis.com/auth/drive.file`。
- 2026-12-28 實測：登入與刷新都成功（[ADR-014](../../adr/adr-014-device-flow.zh-TW.md)）。

## 網頁應用程式

登記一個 Web application 類型的 OAuth client，以回呼網址作為它的 redirect URI，再依
[ASP.NET Core](../guides/aspnetcore.md) 或 [ASP.NET（System.Web）](../guides/aspnet-system-web.md) 的說明設定。
網頁應用程式也可以用從 `https://accounts.google.com` 讀取的 [`OidcOAuth2Options`](openid-connect.md) 登入 Google。

## Token 與使用者

- Google 只在授權請求以 `access_type=offline` 要求時才回 refresh token。2026-12-08 的實測
  （[polhem-dev/polhem-md#157](https://github.com/polhem-dev/polhem-md/issues/157)）中，Desktop app client 不帶這個參數就拿不到。
  以 `AuthorizationParameters` 加上這個參數；Google 只在第一次同意時回 refresh token，所以網頁應用程式要再拿一次時另外加
  `prompt=consent`：

  ```csharp
  options.AuthorizationParameters["access_type"] = "offline";
  ```

- Desktop app client 刷新 token 時也必須帶 client secret，`LoopbackOAuth2Client.RefreshTokenAsync` 會送出。
- `UserId` 是 `sub` claim，一個以字串表示的數字。

## 撤銷 token

**撤銷一個 token 會移除使用者授予整個 Google Cloud 專案的所有權限**，專案裡的每一個 client、每一台裝置都受影響
（[Google 的文件](https://developers.google.com/identity/protocols/oauth2/native-app#tokenrevoke)）。如果同一個專案放了兩個應用程式的 client，
在其中一個解除連結，另一個也會失去存取權。`RevokeTokenAsync` 適合解除連結或刪除帳號，不適合登出某一台裝置。

- Google 接受 refresh token 與 access token。撤銷 access token 會連帶撤銷它的 refresh token。
- 撤銷早已失效的 token 會算完成，送出根本不是 token 的文字也一樣。
- Google 的文件說撤銷可能要過一段時間才完全生效；實測時 token 立刻就不能用了。
- 在瀏覽器裡，如果 Google 不讓網頁讀取回應，即使 token 已經撤銷，`RevokeTokenAsync` 也可能擲出 `HttpRequestException`。2026-12-28 這個端點有送出
  允許的標頭，但 Google 的[文件](https://developers.google.com/identity/protocols/oauth2/javascript-implicit-flow#tokenrevoke)說它不支援跨來源請求，
  所以不要依賴這些標頭。

以上於 2026-12-28 以同一個專案的兩個桌面 client 實測：撤銷其中一個 client 的 token，另一個 client 的 token 也失效
（[ADR-015](../../adr/adr-015-token-revocation.zh-TW.md)）。

見[撤銷 token](../guides/results-and-errors.md#撤銷-token)。

## 不登入使用者、只呼叫 Google API

要呼叫 Google API（例如 Drive）、不需要知道使用者身分的應用程式，用 `AuthorizeAsync` 取代 `SignInAsync`。
它只回 token、不讀使用者：不呼叫使用者資訊端點、也不檢查 ID token，所以 scopes 不必包含 `openid`、`email` 或 `profile`。

Google 的桌面版檔案選擇器是一個例子。它在同一個授權請求裡、同意畫面之後出現，而且只接受單獨的
`https://www.googleapis.com/auth/drive.file` scope。導回時以 `picked_file_ids`（逗號分隔的 ID）帶回選中的檔案，
結果的 `CallbackParameters` 讀得到：

```csharp
var options = new GoogleOAuth2Options
{
    ClientId = "your-client-id",
    ClientSecret = "your-client-secret",
    RedirectUri = "http://127.0.0.1:0/callback",
    Scopes = new[] { "https://www.googleapis.com/auth/drive.file" }
};
options.AuthorizationParameters["access_type"] = "offline";
options.AuthorizationParameters["prompt"] = "consent";
options.AuthorizationParameters["trigger_onepick"] = "true";
options.AuthorizationParameters["allow_multiple"] = "true";
options.AuthorizationParameters["allow_folder_selection"] = "true";
options.AuthorizationParameters["mimetypes"] = "text/markdown";

var client = new LoopbackOAuth2Client(options);
TokenAuthorizationResult result = await client.AuthorizeAsync();

if (result.IsSuccess && result.CallbackParameters.TryGetValue("picked_file_ids", out string? ids))
    Console.WriteLine($"Picked {ids}; refresh token: {result.Token.RefreshToken is not null}");
```

- `trigger_onepick=true` 會顯示選擇器，Google 要求同時帶 `prompt=consent`。`allow_multiple`、`allow_folder_selection`
  與 `mimetypes` 為選填。
- 這些參數與 scope 的限制，是 2026-12-08 以 Desktop app client 實測的結果
  （[polhem-dev/polhem-md#157](https://github.com/polhem-dev/polhem-md/issues/157)）。
- 函式庫自己設定的參數（例如 `state`、`redirect_uri`、`code_challenge`）不能用這個方式設定：client 建立時就會拒絕。

## 沒有後端的應用程式

沒有後端的應用程式無法保管 client secret。在 Android 與瀏覽器上，Google 各有一種方式發給它所要求 scopes 的 access token，
兩者都不登入使用者。

### Android

Google Identity Services 的 `AuthorizationClient`（`play-services-auth` 程式庫，.NET 的 binding 是
`Xamarin.GooglePlayServices.Auth`）會在裝置上回傳 access token，不經過本函式庫
（[Authorize access to user data](https://developer.android.com/identity/authorization)）。它不回 refresh token：
token 過期時應用程式要再要一次，只要使用者的授權還在，這一步不會顯示任何畫面。Polhem MD 在 Android 上就是這樣呼叫
Google Drive（[polhem-dev/polhem-md#251](https://github.com/polhem-dev/polhem-md/issues/251)）。

### 瀏覽器

登記一個 Web application 類型的 OAuth client，把應用程式的來源登記為已授權的 JavaScript 來源，並以 `Polhem.OAuth2.Wasm`
的回呼頁（例如 `https://app.example.com/_content/Polhem.OAuth2.Wasm/callback.html`）作為 redirect URI。應用程式不設定 client secret，改用 `AppOAuth2Client.AuthorizeImplicitAsync`
取得 access token，因為 Web application client 拒絕不帶 client secret 的換 code（[ADR-012](../../adr/adr-012-browser-sign-in.zh-TW.md)）。

- 2026-12-13 在 Chrome 上實測：要求 `https://www.googleapis.com/auth/drive.file` scope 的 client 拿到有效 3599 秒的 Bearer token，
  沒有 refresh token，Drive API 接受了它。再授權一次時，只請使用者選擇帳號。
- token 放在回呼網址的 fragment 裡傳回，而 OAuth 2.1 已拿掉 implicit grant。

見[Google：沒有後端也能取得 access token](../guides/browser.md#google沒有後端也能取得-access-token)。

## 有後端的應用程式

有自家後端的應用程式由後端登入：網頁前端走網頁登入，桌面與行動應用程式經由後端中轉。見[有後端的應用程式](../guides/separate-back-end.md)。
