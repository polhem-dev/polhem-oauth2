# 瀏覽器上的 .NET

[English](../../en/guides/browser.md) | **繁體中文**

`Polhem.OAuth2.Wasm` 讓在瀏覽器裡以 WebAssembly 執行的 .NET 登入，例如以靜態檔案部署的 Avalonia.Browser 或 Blazor
WebAssembly 應用程式。登入在 popup 裡進行，provider 導回套件附帶的回呼頁（[ADR-012](../../adr/adr-012-browser-sign-in.zh-TW.md)）。

## 什麼時候該用別的做法

- **有後端的應用程式**由後端登入，瀏覽器不會拿到 provider 的 token。見[有後端的應用程式](separate-back-end.md)。
- **Blazor WebAssembly 搭配標準的 OpenID Connect provider**，用微軟自己的套件：
  `Microsoft.AspNetCore.Components.WebAssembly.Authentication`，Microsoft Entra ID 則是
  `Microsoft.Authentication.WebAssembly.Msal`。它們與 Blazor 的授權機制整合，本套件沒有。

本套件涵蓋它們做不到的部分：其他框架（例如 Avalonia.Browser）、沒有 OpenID Connect 的 provider，以及 Google 的 access token。

實測環境是 macOS 上的 Chrome，搭配 Avalonia.Browser 與 Blazor WebAssembly。其他在 WebAssembly 上的 .NET 框架，以及
Firefox 與 Safari，都沒有測過。

## 安裝

```sh
dotnet add package Polhem.OAuth2.Wasm
```

套件的目標框架是 `net10.0`，會一併帶入 `Polhem.OAuth2`。

## 登入

`BrowserPopup.AuthenticateAsync` 是 `AppOAuth2Client` 用來開啟登入的函式，角色和 [.NET MAUI 應用程式](maui.md)裡的
`WebAuthenticator` 相同：

```csharp
using Polhem.OAuth2;
using Polhem.OAuth2.Wasm;

var options = new AzureOAuth2Options
{
    ClientId = "your-client-id",
    RedirectUri = "https://app.example.com/_content/Polhem.OAuth2.Wasm/callback.html"
};
var client = new AppOAuth2Client(options, BrowserPopup.AuthenticateAsync);

// 在使用者點擊的處理常式裡：
AuthorizationResult result = await client.SignInAsync();
```

- 在使用者點擊的處理常式裡呼叫 `SignInAsync`，之前不能有任何 `await`。瀏覽器只在處理點擊的當下允許開 popup，而這個呼叫會在
  第一個 `await` 之前開啟它。被瀏覽器擋下的 popup 會成為帶 `PopupBlockedException` 的失敗結果。
- 使用者關閉 popup，會成為帶 `OperationCanceledException` 的失敗結果；provider 回傳錯誤（例如 `access_denied`）則是帶
  `OAuth2Exception` 的失敗結果。
- 瀏覽器載入不了套件的 `popup.js` 時（例如離線），`SignInAsync` 會擲出 `JSException`，不是回傳失敗的結果。請接住它，讓使用者
  再試一次。
- 不要設定 client secret：網頁下載的一切都是公開的。client 一律使用 PKCE。
- 只呼叫 API 的應用程式用 `AuthorizeAsync`，它只回 token、不讀使用者；provider 會發 refresh token 給瀏覽器時，用
  `RefreshTokenAsync` 更新。
- client 只回傳 token，不替你保存。存在哪裡由應用程式決定：放記憶體，頁面關掉就沒了；`sessionStorage` 與 `localStorage`
  則是同一個來源上的任何腳本都讀得到。沒有 store 的 [`TokenSession`](keeping-users-signed-in.md#在瀏覽器裡) 會把 token 留在記憶體並更新。
- 使用者資訊只留在瀏覽器裡，不能當作伺服器端的身份證明。

## 回呼頁

套件以 static web asset 的形式附帶 `callback.html`。Avalonia.Browser 與 Blazor WebAssembly 不需任何設定，就會在
`_content/Polhem.OAuth2.Wasm/callback.html` 提供它，開發時與發佈後的 `wwwroot` 都一樣。

- 把 `https://<你的來源>/_content/Polhem.OAuth2.Wasm/callback.html` 登記為回呼網址，並帶上應用程式部署所在的路徑，例如
  `https://example.github.io/app/_content/Polhem.OAuth2.Wasm/callback.html`。要求登記單頁應用程式來源的 provider
  （例如 Auth0 的 allowed web origins），填 `https://<你的來源>`。
- 回呼網址必須是 `https`。`http` 會被拒絕，`localhost` 也一樣，所以開發伺服器要用 https 執行，例如在
  `launchSettings.json` 裡設定 `https` 網址。
- 回呼頁透過 `window.opener` 把網址交回應用程式；provider 的 `Cross-Origin-Opener-Policy` 可能切斷 opener，所以也會經由
  `BroadcastChannel` 傳遞。兩條路都不會離開應用程式的來源，而且應用程式只接受落在回呼網址、state 與自己請求相符的回呼。
- 伺服器有送 `Content-Security-Policy` 的話，要允許 `_content/Polhem.OAuth2.Wasm/` 的腳本，並在 `connect-src` 允許
  provider 的 token 與使用者資訊端點。

## 各家 provider

只有在瀏覽器上接受 public client、且允許跨來源呼叫 token 端點的 provider，才能直接登入：

| Provider | 在瀏覽器上 |
|----------|------------|
| [Google](../providers/google.md#瀏覽器) | 取得 access token，不登入使用者：`AuthorizeImplicitAsync`（見下文） |
| [Microsoft Entra ID](../providers/microsoft-entra-id.md#瀏覽器) | 可登入，使用單頁應用程式平台 |
| [Auth0](../providers/auth0.md#瀏覽器)、[Okta](../providers/okta.md#瀏覽器) | 依其文件支援單頁應用程式；未實測 |
| [其他 OpenID Connect provider](../providers/openid-connect.md#瀏覽器)、[其他 OAuth2 provider](../providers/other-oauth2.md#瀏覽器) | 視 provider 是否允許 |
| Facebook、LINE、GitHub、Apple | 需要後端：它們的 token 端點都要求 client secret |

這張表依據的實測結果在 [ADR-012](../../adr/adr-012-browser-sign-in.zh-TW.md#實測結果)。

## Google：沒有後端也能取得 access token

Google 的 Web application client 拒絕不帶 client secret 的換 code，所以沒有後端的應用程式改用 implicit grant 取得 access token：

```csharp
var options = new GoogleOAuth2Options
{
    ClientId = "your-client-id",
    RedirectUri = "https://app.example.com/_content/Polhem.OAuth2.Wasm/callback.html",
    Scopes = new[] { "https://www.googleapis.com/auth/drive.file" }
};
var client = new AppOAuth2Client(options, BrowserPopup.AuthenticateAsync);

TokenAuthorizationResult result = await client.AuthorizeImplicitAsync();
if (result.IsSuccess)
    Console.WriteLine($"Valid for {result.Token.ExpiresIn}");
```

- access token 放在回呼網址的 fragment 裡傳回，Google 也不發 refresh token。一小時後到期，使用者要再點一次；Google 不會再要求同意，
  但可能請使用者選擇帳號。
- OAuth 2.1 已拿掉 implicit grant。這裡仍提供，是因為 Google 沒有給沒有後端的瀏覽器應用程式其他做法。
- 即使 Google 已經[撤銷 token](../providers/google.md#撤銷-token)，`RevokeTokenAsync` 仍可能擲出例外，因為 Google 的文件說那個端點不支援跨來源請求。
- 它只做授權，不回傳使用者。發給其他應用程式的 token 看起來一模一樣，所以它無法證明使用者是誰。

## Trimming 與 AOT

`Polhem.OAuth2` 與 `Polhem.OAuth2.Wasm` 都相容於 trimming 與 AOT；以 trimming 發佈 Avalonia.Browser 應用程式時，沒有來自它們的警告。

## 範例

[OAuthBrowser](../../../samples/OAuthBrowser) 範例是 Avalonia.Browser 應用程式，會為設定檔裡有 `Browser` 區段的每家 provider
提供登入，並取得 Google 的 access token。見[範例](samples.md)。
