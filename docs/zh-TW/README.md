# Polhem.OAuth2 文件

[English](../en/README.md) | **繁體中文**

用 OAuth2 與 OpenID Connect 登入 .NET 應用程式：桌面、主控台、.NET MAUI、瀏覽器上的 WebAssembly、ASP.NET Core 與
ASP.NET（System.Web）。

設定一種登入要讀兩份文件：一份是你的[應用程式類型](#1-應用程式類型)，一份是使用者要用的[登入帳號](#2-登入帳號)。
哪些組合可以使用，見[支援的帳號](../../README.zh-TW.md#支援的帳號)一表。

## 1. 應用程式類型

應用程式有自家後端時，不論前端是哪一種，都先讀[有後端的應用程式](guides/separate-back-end.md)。

| 文件 | 內容 |
|------|------|
| [桌面與主控台應用程式](guides/desktop.md) | 在 Windows、macOS、Linux 上以系統瀏覽器登入，直接登入或經由後端 |
| [.NET MAUI 應用程式](guides/maui.md) | 在 Android、iOS、Mac Catalyst 上登入，直接登入或經由後端 |
| [瀏覽器上的 .NET](guides/browser.md) | 在 Avalonia.Browser 與 Blazor WebAssembly 以 popup 登入 |
| [ASP.NET Core](guides/aspnetcore.md) | 為每個 provider 註冊 client，以及登入與回呼端點 |
| [ASP.NET（System.Web）](guides/aspnet-system-web.md) | .NET Framework 上的 Web Forms 與 MVC 使用同樣的登入 |
| [其他伺服器端框架](guides/other-server-frameworks.md) | 只用核心套件執行網頁登入 |
| [在另一台裝置輸入代碼登入](guides/device-flow.md) | device flow，給沒有瀏覽器的終端機、遠端主機或電視使用 |
| [有後端的應用程式](guides/separate-back-end.md) | 為什麼由後端登入，以及各種前端如何經由後端登入 |

## 2. 登入帳號

每份文件說明要向 provider 登記什麼、要設定哪些 options，以及結果包含什麼。

| 文件 | 帳號 |
|------|------|
| [Google](providers/google.md) | Google 帳號，以及不登入使用者、只取得 Google API 的 access token |
| [Facebook](providers/facebook.md) | Facebook 帳號，透過 Facebook Login |
| [LINE](providers/line.md) | LINE 帳號，透過 LINE Login channel |
| [Microsoft Entra ID](providers/microsoft-entra-id.md) | Microsoft 的公司、學校與個人帳號 |
| [Auth0](providers/auth0.md) | Auth0 tenant 的使用者 |
| [Okta](providers/okta.md) | Okta org 的使用者 |
| [GitHub](providers/github.md) | GitHub 帳號，透過 GitHub App 或 OAuth App |
| [Sign in with Apple](providers/apple.md) | Apple 帳號 |
| [其他 OpenID Connect provider](providers/openid-connect.md) | 任何遵循 OpenID Connect 的 provider，例如 Keycloak 或 GitLab |
| [其他 OAuth2 provider](providers/other-oauth2.md) | 任何支援 OAuth2、但不支援 OpenID Connect 的 provider，例如 Bitbucket Cloud |

## 3. 共通主題

| 文件 | 內容 |
|------|------|
| [所有 provider 共用的 Options](guides/options.md) | 每種帳號的 options 型別，以及它們共通的設定 |
| [結果、token 與錯誤](guides/results-and-errors.md) | 登入會回傳什麼、如何更新與撤銷 token，以及哪些失敗放在結果裡、哪些會往外拋 |
| [讓使用者保持登入](guides/keeping-users-signed-in.md) | 以 `TokenSession` 更新與保存 token，並隨 `HttpClient` 的請求送出 |
| [識別使用者](guides/identifying-users.md) | 如何認出同一位使用者，以及 email 何時可以信任 |
| [網頁應用程式：登入狀態怎麼保存](guides/web-sign-in-state.md) | 保存進行中登入的 cookie，以及伺服器需要的設定 |

## 4. 範例與遷移

| 文件 | 內容 |
|------|------|
| [Samples](guides/samples.md) | 範例應用程式，以及執行方式 |
| [從 Bee.OAuth2 遷移](guides/migrating-from-bee-oauth2.md) | Bee.OAuth2 的各個套件與型別由什麼取代 |

## 其他文件

- [API 參考](https://docs.polhem.dev/polhem-oauth2/api)：每個套件的公開型別（英文）
- [更新紀錄](../../CHANGELOG.zh-TW.md)
- [架構決策紀錄](../adr/README.zh-TW.md)：設計背後的理由
