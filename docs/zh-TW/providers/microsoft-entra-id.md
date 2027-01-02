# Microsoft Entra ID

[English](../../en/providers/microsoft-entra-id.md) | **繁體中文**

`AzureOAuth2Options` 透過 Microsoft Entra ID 與 OpenID Connect，以 Microsoft 的公司、學校或個人帳號登入，
結果的 provider 名稱是 `Azure`。

## Options

- `ClientId` 與 `RedirectUri` 為必填。所有 provider 共用的 options，
  見[所有 provider 共用的 Options](../guides/options.md)。client ID 以 GUID 的方式與 ID token 比對，大小寫不影響。
- Microsoft Entra ID 預設使用 `common` tenant。只註冊在單一 tenant 的應用程式，要把 `Tenant` 設成該 tenant 的 ID
  或網域名稱。

## 桌面與主控台應用程式

| 平台 | 回呼網址 | port |
|------|----------|------|
| Mobile and desktop applications，登記為 `http://localhost` | `http://localhost:0` | 被忽略 |

- 這個登記方式已於 2026-09-14 實測，沒送 client secret 也換 token 成功
  （[ADR-004](../../adr/adr-004-system-browser-loopback.zh-TW.md)）。
- 只在內嵌瀏覽器裡才能運作的網址，例如 `https://login.microsoftonline.com/common/oauth2/nativeclient`，
  無法搭配系統瀏覽器使用。

## .NET MAUI 應用程式

- iOS 與 Mac Catalyst 登記 iOS/macOS 平台，回呼網址為 `msauth.<bundle id>://auth`；或在「行動應用程式與桌面應用程式」下
  登記自訂 URI。
- Android 登記 Android 平台，填套件名稱與簽章雜湊，回呼網址為 `msauth://<package>/<signature hash>`；或登記自訂 URI。
- Microsoft Entra ID 只能登記兩個斜線的自訂 scheme，也就是 `<scheme>://<path>`。
- Microsoft 要求個人帳號確認應用程式來自可信任的來源。

見[.NET MAUI 應用程式](../guides/maui.md)，以及 [ADR-006](../../adr/adr-006-app-sign-in.zh-TW.md) 的實測。

## 以裝置代碼登入

在應用程式的驗證設定允許公開用戶端流程，再以 `DeviceOAuth2Client` 登入。見[在另一台裝置輸入代碼登入](../guides/device-flow.md)。

- 使用者拒絕時的錯誤代碼是 `authorization_declined`，不是 `access_denied`。
- Microsoft Entra ID 不提供 `VerificationUriComplete`。
- 組織可以用條件式存取封鎖這個流程。
- 2026-12-28 以 `common` tenant 實測：個人帳號登入與刷新成功，公司帳號登入成功（[ADR-014](../../adr/adr-014-device-flow.zh-TW.md)）。
  Microsoft 的文件說，個人帳號可能會被要求再登入一次。

## 網頁應用程式

把回呼網址登記為 web 平台的 redirect URI，再依 [ASP.NET Core](../guides/aspnetcore.md) 或
[ASP.NET（System.Web）](../guides/aspnet-system-web.md) 的說明設定。

### 只以一個 tenant 登入，並檢查它

`AzureOAuth2Options` 不檢查 issuer，所以 `UserInfo.Issuer` 是 null。只給一個組織使用的應用程式可以改用 `OidcOAuth2Options`，它會拒絕其他 tenant 的
ID token：

```csharp
var contoso = await OidcOAuth2Options.FromDiscoveryAsync("https://login.microsoftonline.com/<tenant ID>/v2.0");
contoso.ProviderName = "Contoso";
contoso.ClientId = "your-client-id";
contoso.ClientSecret = "your-client-secret";
contoso.RedirectUri = "https://localhost:7032/auth/callback";
contoso.RequireIdToken = true;
builder.Services.AddOAuth2Client("Contoso", contoso);
```

1. 在 Microsoft Entra 系統管理中心註冊應用程式，帳戶類型選「僅此組織目錄中的帳戶」。
2. 把回呼網址加為 web 平台的 redirect URI，並建立 client secret。它會到期，請及時更換。
3. 使用目錄（tenant）ID，也就是一個 GUID。`common` 與 `organizations` 不能用，因為它們的 issuer 是樣板。也不要用網域名稱：discovery 文件的 issuer
   寫的是 ID，`FromDiscoveryAsync` 會拒絕。

這種做法已於 2027-01-02 以真實的 tenant 實測登入（[ADR-018](../../adr/adr-018-client-source.zh-TW.md)）。

## Token 與使用者

- `Scopes` 含 `offline_access` 時，Microsoft Entra ID 會發 refresh token。
- `UserId` 是 `sub` claim，同一個使用者登入不同的應用程式時，這個值也不同。需要跨應用程式一致的識別時，
  `Token.IdToken` 裡的 `oid` claim 在每個應用程式都相同；使用前要先驗證這個 token。

## 撤銷 token

Microsoft Entra ID 沒有 RFC 7009 的撤銷端點，所以 `RevokeTokenAsync` 擲出 `NotSupportedException`。Microsoft Graph 的
[`revokeSignInSessions`](https://learn.microsoft.com/graph/api/user-revokesigninsessions) 不能當作替代：它會讓該使用者在**所有**應用程式的
refresh token 失效，需要額外的權限，也不支援個人帳號。要登出你的應用程式，刪除它保存的 token 即可。

## 瀏覽器

登記單頁應用程式（single-page application）平台，以 `Polhem.OAuth2.Wasm` 的回呼頁作為回呼網址，例如
`https://app.example.com/_content/Polhem.OAuth2.Wasm/callback.html`。換 code 時使用 PKCE、不帶 client secret，而 Microsoft Entra ID 允許瀏覽器發出這個請求：2026-12-13 在 Chrome 上
實測登入與刷新 token 都成功（[ADR-012](../../adr/adr-012-browser-sign-in.zh-TW.md)）。依 Entra ID 的文件，發給單頁應用程式的
refresh token 有效期為 24 小時。見[瀏覽器上的 .NET](../guides/browser.md)。

## 有後端的應用程式

有自家後端的應用程式由後端登入：網頁前端走網頁登入，桌面與行動應用程式經由後端中轉。見[有後端的應用程式](../guides/separate-back-end.md)。
