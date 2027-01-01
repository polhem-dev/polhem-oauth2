# 識別使用者

[English](../../en/guides/identifying-users.md) | **繁體中文**

有自己帳號資料的應用程式，要在使用者下次登入時認出是同一個人。本文說明該用哪些值識別，以及函式庫對這些值做了哪些檢查。

- 以 provider 名稱加上 `UserInfo.UserId` 識別使用者，不要用 `Email`：email 可能變更，而且各 provider 是否驗證過 email 並不一致。
- OpenID Connect provider（Google、Auth0、Okta、Microsoft Entra ID、Sign in with Apple 與 `OidcOAuth2Options`）的
  `email_verified` claim 為 false 時，`Email` 是 null。不送這個 claim 的 provider（例如 Microsoft Entra ID）回傳的 email
  沒有標示是否驗證過，所以不要只憑 email 把一次登入連結到既有帳號。
- provider 名稱是 `AuthorizationResult.ProviderName`：`Google`、`Facebook`、`LINE`、`Azure`（Microsoft Entra ID）、`Auth0`、`Okta`、`GitHub`、
  `Apple`，或 `OidcOAuth2Options`、`OAuth2Options` 的 `ProviderName`。
  它與 client 註冊時使用的名稱無關。
- `UserId` 是什麼、email 從哪裡來，各 provider 不同；各 provider 文件的「Token 與使用者」一節有說明。例如 Microsoft Entra ID
  與 Facebook 的 `UserId`，在使用者登入的每個應用程式都不同。
- 使用 `OAuth2Options` 時，兩者都是應用程式的 `MapUser` 回傳的值。函式庫只拒絕空的 `UserId`，不做其他檢查，也不檢查 ID token。
  請對應到 provider 不會再給其他帳號的 ID，見[其他 OAuth2 provider](../providers/other-oauth2.md#對應使用者)。
- 函式庫會讀取自己這次登入、直接從 token 端點取得的 ID token。Sign in with Apple，以及沒有使用者資訊端點的
  `OidcOAuth2Options`，從它取得使用者；LINE 則從它取得 email。Google、Auth0、Okta、Microsoft Entra ID，以及有使用者資訊端點的
  `OidcOAuth2Options`，在回應帶有 ID token 時，使用者資訊的 subject 必須與 ID token 相同。
- 這些檢查都要求 ID token 是發給這個 client 的。Google、Auth0、Sign in with Apple，以及設定了 `Issuer` 的 `OidcOAuth2Options`
  會檢查 issuer；Okta 與 Microsoft Entra ID 的 issuer 不由 options 固定，所以不檢查，LINE 也不檢查。簽章不檢查，
  因為經 TLS 直接從 token 端點取得的 token 不需要。各項檢查記錄在 [ADR-008](../../adr/adr-008-generic-openid-connect-provider.zh-TW.md)。
- 除此之外，`Token.IdToken` 是 provider 原樣回傳的內容，要在其他地方（例如另一個後端）依賴其中的 claim 前，請先自行驗證。

## Issuer 與 subject

OpenID Connect provider 以 issuer 表明自己，以 subject（也就是 `UserId`）識別使用者。provider 名稱可能改變時，例如由管理者設定 provider
（[執行期會變動的 provider](aspnetcore.md#執行期會變動的-provider)），改用 `UserInfo.Issuer` 加 `UserInfo.UserId`，不要用 provider 名稱。

- 函式庫把 ID token 的 issuer 與 options 比對過，才會設定 `Issuer`：Google、Auth0、Sign in with Apple，以及設定了 `Issuer` 的
  `OidcOAuth2Options`。要依賴它時，**請拒絕 `Issuer` 是 null 的使用者**。使用 `OAuth2Options` 時，它是 `MapUser` 設定的值。
- `Issuer` 的可靠程度取決於 options：ID token 可信，是因為它來自 options 的 token 端點。issuer 與端點請從 discovery 文件取得，並且只讓可信任的
  管理者變更。
- 有使用者資訊端點的 provider 可能不給 ID token，這時 `Issuer` 是 null。`OidcOAuth2Options.RequireIdToken` 會讓這種登入失敗。
- `IdTokenClaimsJson` 是 ID token 的內容，例如用來讀取 tenant。函式庫檢查 audience、subject，以及上述的 issuer，不檢查其他 claim。
- 後端中轉的 `RedeemAppCodeAsync` 也會回傳這兩個值。
- subject 可能只屬於一個 client ID，Microsoft Entra ID 就是如此。這種應用程式換了 client ID 之後，使用者的 subject 也會不同，必須重新連結。
