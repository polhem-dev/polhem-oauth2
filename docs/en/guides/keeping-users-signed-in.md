# Keeping users signed in

**English** | [繁體中文](../../zh-TW/guides/keeping-users-signed-in.md)

`TokenSession` keeps the tokens of a signed-in user, refreshes them before they expire, and stores them for the next run of the
application. It is for an application on the user's own device: desktop, console, .NET MAUI, or .NET in the browser. It does not cover
[web applications](#web-applications).

```csharp
using Polhem.OAuth2;

var client = new LoopbackOAuth2Client(options);
var session = new TokenSession(client.RefreshTokenAsync, store);   // The store is described below.

if (!await session.IsSignedInAsync())
{
    AuthorizationResult result = await client.SignInAsync();
    if (result.IsSuccess)
        await session.StartAsync(result.Token);
}

string accessToken = await session.GetAccessTokenAsync();
```

- `LoopbackOAuth2Client`, `AppOAuth2Client` and `DeviceOAuth2Client` all work, with any provider, and so does the result of `AuthorizeAsync`.
- Keep one `TokenSession` for each account and use it everywhere. Callers that need a new token at the same time share one refresh.
- Ask for the token before each request instead of keeping it, or let the [handler](#sending-the-token-with-httpclient) do it.
- A session needs a refresh token to last. Whether the provider issues one is in
  [its document](results-and-errors.md), under "Tokens and users". Without one, the user signs in again when the access token expires.
- A caller that cancels stops waiting, but the refresh goes on and its result is kept. Many providers have already invalidated the old
  refresh token by then.
- The refresh ends at the timeout of the client's `HttpClient`. Do not give it an infinite one.

## When the user has to sign in again

```csharp
try
{
    string accessToken = await session.GetAccessTokenAsync();
}
catch (SignInRequiredException)
{
    // Ask the user to sign in again.
}
catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or OAuth2Exception or JsonException)
{
    // The token could not be refreshed now. The user stays signed in, so try again later.
}
```

- `SignInRequiredException` means that nobody is signed in, that the access token has expired and there is no refresh token, or that the
  provider no longer accepts the refresh token. The session then deletes the tokens and raises `Changed`. It derives from
  `OAuth2Exception`, so catch it first.
- After any other failure the tokens stay. While the old access token is still valid, the session returns that one instead of throwing.
- `invalid_grant`, and `bad_refresh_token` of GitHub, end a sign-in. For a provider with another code, set
  `TokenSessionOptions.IsSignInRequired`, for example to `ex => ex.Error == "expired_session"`.
  A GitHub App that signs in with a device code needs this too: see [GitHub](../providers/github.md#keep-the-user-signed-in-without-the-secret).
- `Changed` occurs when somebody signs in or out, also in another process that shares the store, and when the sign-in has ended. It can occur
  on any thread. Go to the UI thread before you change the user interface.

## Storing the tokens

`ITokenStore` reads, writes and deletes one text, whose format belongs to the library. Without a store the tokens stay in memory, and the
user signs in again after a restart.

**The text contains the tokens. Keep it in a place that encrypts it for the user**, and never log it or put it into an exception.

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

Read what [`SecureStorage`](https://learn.microsoft.com/dotnet/maui/platform-integration/storage/secure-storage) needs on each platform, such
as the keychain entitlement on iOS and the settings for Auto Backup on Android.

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

- `ProtectedData` encrypts for the current Windows user (DPAPI). It is part of Windows Forms and WPF; other applications add the package
  `System.Security.Cryptography.ProtectedData`. Create the folder of the file first.
- The move replaces the file in one step, so an interrupted write leaves the old tokens or the new ones, not half a file.
- The Windows Credential Manager holds at most
  [2560 bytes](https://learn.microsoft.com/windows/win32/api/wincred/ns-wincred-credentialw) in one entry, which long tokens can exceed.
- The [OAuthDesktop](samples.md) sample uses this store.

### What a store has to do

- **Use one entry for each client.** Two clients that share one would send the refresh token of one provider to the other.
- Return null when there is nothing, and let real failures throw. An exception while reading reaches the caller of the session, and the next
  call reads again.
- When the store fails to write refreshed tokens, the session goes on with the new ones and gives the exception to
  `TokenSessionOptions.OnStoreError`. After a restart the user may have to sign in again. That function must not block until a method of the
  session completes.
- Every operation has to complete or fail in the end. The next one waits for it, and so does the next refresh.
- A key store can ask the user for permission in a dialog. If its API blocks, run it with `Task.Run`, not on the UI thread.
- `StartAsync` and `SignOutAsync` throw the exceptions of the store after they changed the session. When `SignOutAsync` throws, the store may
  still have the tokens.

### Tokens that your application already stores

Pass them to `StartAsync` once, with the time that is left, and delete the old entry:

```csharp
await session.StartAsync(new TokenResponse(
    accessToken, "Bearer", expiresIn: expiresAt - DateTimeOffset.UtcNow, refreshToken, idToken: null, scope: null, rawJson: "{}"));
```

## Sending the token with HttpClient

`TokenSessionHandler` adds the access token to each request, and repeats a request once with a new token after status 401:

```csharp
var http = new HttpClient(new TokenSessionHandler(session, [new Uri("https://api.github.com")])
{
    InnerHandler = new HttpClientHandler()
});

string user = await http.GetStringAsync("https://api.github.com/user");
```

- **The token goes only to the origins you name**, with their scheme, host and port, over `https`. A request to any other address throws
  `InvalidOperationException`. Use another `HttpClient` for other hosts, such as a download address that the API returns.
- An `Authorization` header that you set is replaced.
- A second 401 is returned to you, and the user stays signed in. So is a 401 without a refresh token, and one for a token that is less than a
  minute old.
- A request with a stream as its body is not repeated, because the stream has been read. The token is refreshed, and you get the 401 and
  can send the request again. Texts, forms, byte arrays, JSON, and multipart bodies made of these are repeated.
- When the handler below follows a redirect, the token does not go along, and the request is not repeated. A handler of your own below this
  one that changes the address, the method or the content looks the same, so put it above this one.
- A request belongs to the user who was signed in when it began. When somebody signs in while it waits for a token, it is not sent and throws
  `SignInRequiredException`, although `IsSignedInAsync` returns true. After a 401 it is not repeated.
- The exceptions of `GetAccessTokenAsync` come out of the request, `SignInRequiredException` among them.
- The synchronous `HttpClient.Send` throws `NotSupportedException`.
- Do not use this `HttpClient` for the client that signs in.

Without the handler, pass a token that an API refused with 401 to `ReplaceAccessTokenAsync`, and repeat the request once with the result. When
`Changed` has occurred since the request, do not repeat it: the token may be that of another user.

## Signing out

- `SignOutAsync` deletes the tokens on this device, whatever the store holds by then. The user stays signed in at the provider, in the browser.
- `RevokeAndSignOutAsync` also [revokes](results-and-errors.md#revoke-a-token) the refresh token. Set `TokenSessionOptions.Revoke` to
  `client.RevokeTokenAsync` for it. **With Google, that removes everything that the user granted to the whole project**, on every device, so use it
  when the user unlinks the account, not for an ordinary sign-out.
- The user is signed out locally even when the revocation fails. The exception reaches you, and no token is left to try again with, so tell the
  user to remove the access in their account at the provider.

## Several processes

Two processes that use the same store share one sign-in. Before each refresh, and before it writes the result, a session reads the store again.
It takes over what the other one has written, and raises `Changed` when the other one signed out or signed in again. Until its next refresh it
does not notice.

**That does not cover two processes that act at the same moment.** When both refresh, GitHub refuses the later one, and Auth0 can end the whole
sign-in. The process whose refresh is refused empties the store, which looks like a sign-out to the other one, so the user signs in again in
both. When one signs out while the other writes, the tokens can stay in the store. After a failed
write, a session does not take an empty store for a sign-out, because the write may have emptied it. Let only one
process run, take a lock across processes around the calls that can refresh, or sign in once for each process with a store of its own.

## In the browser

- Leave out the store, and the tokens are lost with the page. **Every script on the origin can read `localStorage` and `sessionStorage`**, so
  storing a refresh token there is a decision to make with care.
- Each tab is a process of its own, with the limits above.
- Google issues no refresh token to a browser. The session returns the access token until it expires and then throws
  `SignInRequiredException`; ask the user to click again.
- The API must allow the `Authorization` header from your origin (CORS).
- .NET in the browser does not tell the handler about a redirect. A redirected request that ends with a 401 is therefore repeated, at its own
  address. The browser does not pass the token on to another origin.

## Web applications

A web application keeps the tokens of many users, often on several servers, and needs a store for each user and a lock that the servers
share. `TokenSession` has neither, so do not register one in an ASP.NET or ASP.NET Core application: **every user would get the tokens of the
last one who signed in.** Store the tokens yourself and call `RefreshTokenAsync` of the client.

[ADR-016](../../adr/adr-016-token-session.md) records the reasons behind this design and what was tested.
