# 所有 provider 共用的 Options

[English](../../en/guides/options.md) | **繁體中文**

每個內建 provider 各有自己的 options 型別；其他 OpenID Connect provider 使用 `OidcOAuth2Options`，其他 OAuth2 provider 使用
`OAuth2Options`：

| Options 型別 | 帳號 |
|--------------|------|
| `GoogleOAuth2Options` | [Google](../providers/google.md) |
| `FacebookOAuth2Options` | [Facebook](../providers/facebook.md) |
| `LineOAuth2Options` | [LINE](../providers/line.md) |
| `AzureOAuth2Options` | [Microsoft Entra ID](../providers/microsoft-entra-id.md) |
| `Auth0OAuth2Options` | [Auth0](../providers/auth0.md) |
| `OktaOAuth2Options` | [Okta](../providers/okta.md) |
| `GitHubOAuth2Options` | [GitHub](../providers/github.md) |
| `AppleOAuth2Options` | [Sign in with Apple](../providers/apple.md) |
| `OidcOAuth2Options` | [其他任何 OpenID Connect provider](../providers/openid-connect.md) |
| `OAuth2Options` | [其他任何 OAuth2 provider](../providers/other-oauth2.md) |

只有單一 provider 才有的設定，例如 Auth0 與 Okta 的 `Domain`，寫在該 provider 的文件裡。

每個 options 型別都衍生自 `OAuth2OptionsBase`，下列設定都在這個型別上。變數或參數要接受任何 provider 的 options 時，請用它當型別。

- `ClientId` 與 `RedirectUri` 為必填，只有 `DeviceOAuth2Client` 不需要 `RedirectUri`。client 建立時會複製並檢查 options，之後再修改原物件不會有影響；options 不合法時當場擲出 `ArgumentException`。
- 所有端點都必須是絕對的 `https` URI，而且不能有 fragment。端點自帶的 query 會被保留，所以可以在端點上加 provider 的參數，
  例如 `https://tenant.auth0.com/authorize?audience=...`。
- `DeviceAuthorizationEndpoint` 是[以裝置代碼登入](device-flow.md)的端點。Google、Microsoft Entra ID、Auth0、Okta 與 GitHub 已設好，
  `OidcOAuth2Options.FromDiscoveryAsync` 也會讀取它。空字串代表 provider 不支援這種登入，只有 `DeviceOAuth2Client` 會用到。
- `RevocationEndpoint` 是 [`RevokeTokenAsync`](results-and-errors.md#撤銷-token) 送出 token 的端點。Google、LINE、Sign in with Apple、Auth0 與 Okta
  已設好，`OidcOAuth2Options.FromDiscoveryAsync` 也會讀取它。空字串代表 provider 沒有這個端點。替換內建 provider 的 `TokenEndpoint` 時，
  這個端點也要一起替換：對這些 provider，兩個端點在不同主機時，client 會拒絕送出 token。只換了同一主機上的路徑時則不會發現。
- `UsePkce` 預設為 `true`。
- `Issuer` 與 `RequireCallbackIssuer` 只有 `OidcOAuth2Options` 與 `OAuth2Options` 才有，用來檢查導回來自哪一家 provider。
  見[多家 provider](../providers/openid-connect.md#多家-provider)。
- `AuthorizationParameters` 在 provider 自己的參數之後，替授權請求（或取得裝置代碼的請求）加上其他參數，例如 [Google](../providers/google.md)
  的 `access_type=offline`。函式庫或 provider 自己設定的參數名稱（例如 `state`、`redirect_uri`、`code_challenge`，不分大小寫），
  client 建立時就會拒絕。
- `ClientAuthentication` 決定 client secret 怎麼送到 token 端點：放在請求本文（`ClientSecretPost`，預設值），或放在 HTTP Basic
  標頭（`ClientSecretBasic`）。provider 把應用程式登記為 `client_secret_basic`、且不接受本文裡的 secret 時，請設為
  `ClientSecretBasic`。[Okta](../providers/okta.md) 的網頁應用程式預設就是這樣登記。
