# 讓使用者保持登入

[English](../../en/guides/keeping-users-signed-in.md) | **繁體中文**

`TokenSession` 保管已登入使用者的 token，在到期前更新，並存起來供應用程式下次啟動時使用。它適用於在使用者自己的裝置上執行的應用程式：
桌面、主控台、.NET MAUI，以及在瀏覽器裡執行的 .NET。[網頁應用程式](#網頁應用程式)不適用。

```csharp
using Polhem.OAuth2;

var client = new LoopbackOAuth2Client(options);
var session = new TokenSession(client.RefreshTokenAsync, store);   // store 的寫法見下文

if (!await session.IsSignedInAsync())
{
    AuthorizationResult result = await client.SignInAsync();
    if (result.IsSuccess)
        await session.StartAsync(result.Token);
}

string accessToken = await session.GetAccessTokenAsync();
```

- `LoopbackOAuth2Client`、`AppOAuth2Client` 與 `DeviceOAuth2Client` 都能搭配任何 provider 使用，`AuthorizeAsync` 的結果也一樣。
- 每個帳號只建立一個 `TokenSession`，並在各處共用。同時需要新 token 的呼叫端會共用同一次更新。
- 每次送出請求前都向 session 要 token，不要自己留著；也可以交給 [handler](#隨-httpclient-送出-token)。
- 有 refresh token 才能長期保持登入。provider 會不會發，見[各 provider 文件](results-and-errors.md)的「Token 與使用者」一節。
  沒有的話，access token 到期後使用者要重新登入。
- 呼叫端取消時只是不再等待，更新會繼續並保存結果，因為許多 provider 這時已經讓舊的 refresh token 作廢了。
- 更新的時間上限是 client 的 `HttpClient` 的逾時設定，不要設成無限。

## 何時必須重新登入

```csharp
try
{
    string accessToken = await session.GetAccessTokenAsync();
}
catch (SignInRequiredException)
{
    // 請使用者重新登入。
}
catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or OAuth2Exception or JsonException)
{
    // 目前無法更新 token。使用者維持登入，稍後再試。
}
```

- `SignInRequiredException` 代表沒有人登入、access token 已過期且沒有 refresh token，或 provider 不再接受 refresh token。
  這時 session 會刪除 token 並觸發 `Changed`。它繼承 `OAuth2Exception`，所以要先攔截它。
- 其他失敗都會保留 token。舊的 access token 還有效時，session 會回傳它，不擲出例外。
- `invalid_grant` 與 GitHub 的 `bad_refresh_token` 代表登入已失效。provider 使用其他代碼時，請設定
  `TokenSessionOptions.IsSignInRequired`，例如 `ex => ex.Error == "expired_session"`。
  以裝置代碼登入的 GitHub App 也需要設定，見 [GitHub](../providers/github.md#不帶-secret-時保持登入)。
- 有人登入或登出（包括共用 store 的其他行程），以及登入失效時，都會觸發 `Changed`。它可能在任何執行緒觸發，更新畫面前要先切回 UI 執行緒。

## 保存 token

`ITokenStore` 只讀取、寫入與刪除一段文字，格式由函式庫決定。沒有 store 時，token 只留在記憶體，重新啟動後使用者要再登入一次。

**這段文字包含 token。請存放在會為使用者加密的地方**，不要寫進 log，也不要放進例外。

### .NET MAUI

```csharp
internal sealed class SecureTokenStore(string key) : ITokenStore
{
    public Task<string?> ReadAsync(CancellationToken cancellationToken) => SecureStorage.Default.GetAsync(key);

    public Task WriteAsync(string value, CancellationToken cancellationToken) => SecureStorage.Default.SetAsync(key, value);

    public Task DeleteAsync(CancellationToken cancellationToken)
    {
        SecureStorage.Default.Remove(key);
        return Task.CompletedTask;
    }
}
```

[`SecureStorage`](https://learn.microsoft.com/dotnet/maui/platform-integration/storage/secure-storage) 在各平台有自己的要求，例如 iOS 的
keychain entitlement 與 Android 的自動備份設定，請先讀過它的文件。

### Windows

```csharp
using System.Security.Cryptography;
using System.Text;

internal sealed class ProtectedFileTokenStore(string path) : ITokenStore
{
    public async Task<string?> ReadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
            return null;
        byte[] content = await File.ReadAllBytesAsync(path, cancellationToken);
        return Encoding.UTF8.GetString(ProtectedData.Unprotect(content, null, DataProtectionScope.CurrentUser));
    }

    public async Task WriteAsync(string value, CancellationToken cancellationToken)
    {
        byte[] content = ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser);
        await File.WriteAllBytesAsync(path + ".tmp", content, cancellationToken);
        File.Move(path + ".tmp", path, overwrite: true);
    }

    public Task DeleteAsync(CancellationToken cancellationToken)
    {
        File.Delete(path);
        // A write that could not replace the file leaves this one, which has tokens too.
        File.Delete(path + ".tmp");
        return Task.CompletedTask;
    }
}
```

- `ProtectedData` 以目前的 Windows 使用者加密（DPAPI）。Windows Forms 與 WPF 已內建，其他應用程式請加入套件
  `System.Security.Cryptography.ProtectedData`。檔案所在的資料夾要先建立好。
- 以搬移一次換掉整個檔案，所以寫到一半中斷時，留下的是舊的或新的 token，不會是半個檔案。
- Windows 認證管理員的單筆上限是
  [2560 bytes](https://learn.microsoft.com/windows/win32/api/wincred/ns-wincred-credentialw)，較長的 token 可能放不下。
- [OAuthDesktop](samples.md) 範例使用這個 store。

### 撰寫 store 的注意事項

- **每個 client 使用自己的存放位置。** 兩個 client 共用時，會把其中一個 provider 的 refresh token 送給另一個。
- 沒有內容時回傳 null，真正的失敗就讓例外擲出。讀取時的例外會傳給 session 的呼叫端，下次呼叫會再讀一次。
- store 沒有存成更新後的 token 時，session 會繼續使用新的 token，並把例外交給 `TokenSessionOptions.OnStoreError`。重新啟動後，
  使用者可能要再登入一次。這個函式不可以停下來等 session 的方法完成。
- 每個操作最後都必須完成或失敗，因為下一個操作與下一次更新都會等它。
- 金鑰儲存區可能跳出對話框徵求使用者同意。它的 API 若會阻塞，請用 `Task.Run` 執行，不要放在 UI 執行緒。
- `StartAsync` 與 `SignOutAsync` 會先變更 session，再擲出 store 的例外。`SignOutAsync` 擲出例外時，store 裡可能還有 token。

### 應用程式原本就保存的 token

以剩餘的時間組成 `TokenResponse`，交給 `StartAsync` 一次，再刪除舊的內容：

```csharp
await session.StartAsync(new TokenResponse(
    accessToken, "Bearer", expiresIn: expiresAt - DateTimeOffset.UtcNow, refreshToken, idToken: null, scope: null, rawJson: "{}"));
```

## 隨 HttpClient 送出 token

`TokenSessionHandler` 會在每個請求加上 access token，收到 401 時以新的 token 再送一次：

```csharp
var http = new HttpClient(new TokenSessionHandler(session, [new Uri("https://api.github.com")])
{
    InnerHandler = new HttpClientHandler()
});

string user = await http.GetStringAsync("https://api.github.com/user");
```

- **token 只會送往你指定的來源**，scheme、主機與 port 都要相同，而且必須是 `https`。請求送往其他位址時擲出
  `InvalidOperationException`。其他主機（例如 API 回傳的下載網址）請用另一個 `HttpClient`。
- 你自己設定的 `Authorization` 標頭會被取代。
- 第二次仍是 401 時會回傳給你，使用者維持登入。沒有 refresh token，或 token 取得還不到 1 分鐘時，401 也直接回傳。
- 本文是 stream 的請求不會再送，因為 stream 已經讀過了。token 仍會更新，你會收到那個 401，可以自行重送。
  文字、表單、byte 陣列、JSON，以及由它們組成的 multipart 都會再送。
- 下層的 handler 跟隨重新導向時，token 不會跟著送出，請求也不會再送。你自己的 handler 若會更改位址、方法或內容，放在下層時看起來也一樣，
  所以請放在這個 handler 的上層。
- 請求屬於它開始時登入的使用者。等待 token 期間換了別人登入時，請求不會送出，而是擲出 `SignInRequiredException`，即使
  `IsSignedInAsync` 回傳 true。收到 401 之後也不會再送。
- `GetAccessTokenAsync` 的例外會從請求擲出，包括 `SignInRequiredException`。
- 同步的 `HttpClient.Send` 會擲出 `NotSupportedException`。
- 不要把這個 `HttpClient` 交給負責登入的 client 使用。

不使用 handler 時，把被 API 以 401 拒絕的 token 傳給 `ReplaceAccessTokenAsync`，再以結果重送一次請求。
如果送出請求後觸發過 `Changed`，就不要重送，因為 token 可能已經是另一位使用者的。

## 登出

- `SignOutAsync` 刪除這台裝置上的 token，不論 store 當時的內容是什麼。使用者在瀏覽器裡仍登入著 provider。
- `RevokeAndSignOutAsync` 另外會[撤銷](results-and-errors.md#撤銷-token) refresh token，使用前要把 `TokenSessionOptions.Revoke` 設為
  `client.RevokeTokenAsync`。**以 Google 來說，這會移除使用者授予整個專案的所有權限**，每一台裝置都受影響，所以請在使用者解除連結帳號時使用，
  一般登出不要用。
- 撤銷失敗時，本機一樣已經登出。例外會傳給你，但已經沒有 token 可以重試，請告訴使用者到 provider 的帳號頁面移除授權。

## 多個行程

使用同一個 store 的兩個行程共用同一次登入。session 在每次更新前，以及寫入結果前，都會重讀 store，採用另一個行程寫入的內容；
對方登出或重新登入時會觸發 `Changed`。在下一次更新之前，它不會發現這些變化。

**但這無法涵蓋兩個行程在同一刻的動作。** 兩邊同時更新時，GitHub 會拒絕較晚的那次，Auth0 則可能讓整個登入失效。
更新被拒的行程會清空 store，另一個行程會把它當成登出，所以使用者在兩邊都要重新登入。一邊登出、另一邊正在寫入時，token 可能留在 store 裡。寫入失敗之後，
session 不會把空的 store 當成登出，因為可能是那次寫入清空的。請只允許一個行程執行、
在可能更新的呼叫外加上跨行程的鎖，或讓每個行程各自登入並使用自己的 store。

## 在瀏覽器裡

- 不提供 store 時，頁面關閉後 token 就消失。**同一個來源上的任何腳本都讀得到 `localStorage` 與 `sessionStorage`**，
  要不要把 refresh token 放在那裡，請審慎決定。
- 每個分頁都等同一個獨立的行程，限制同上。
- Google 不發 refresh token 給瀏覽器。session 會一直回傳 access token 到它過期為止，之後擲出 `SignInRequiredException`，
  這時請使用者再點擊一次。
- API 必須允許你的來源送出 `Authorization` 標頭（CORS）。
- 在瀏覽器裡，.NET 不會讓 handler 知道請求被重新導向過，所以重新導向後收到 401 的請求仍會對原本的位址再送一次。
  瀏覽器不會把 token 帶到另一個來源。

## 網頁應用程式

網頁應用程式要保管許多使用者的 token，而且常有多台伺服器，需要為每位使用者準備存放位置，還要有伺服器之間共用的鎖。`TokenSession` 兩者都沒有，
所以不要在 ASP.NET 或 ASP.NET Core 應用程式裡註冊它，**否則每位使用者都會拿到最後登入者的 token**。請自行保存 token，並呼叫 client 的
`RefreshTokenAsync`。

這個設計的理由與測試過的項目，記錄在 [ADR-016](../../adr/adr-016-token-session.zh-TW.md)。
