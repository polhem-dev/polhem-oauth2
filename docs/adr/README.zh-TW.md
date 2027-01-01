# 架構決策紀錄

[English](README.md) | **繁體中文**

每一份紀錄說明 Polhem.OAuth2 的一項設計決策，以及背後的理由。

| 紀錄 | 決策 |
|------|------|
| [ADR-001](adr-001-drop-bee-base.zh-TW.md) | 移除 Bee.Base 相依，state 加密改由套件自帶（加密部分已由 ADR-005 取代） |
| [ADR-002](adr-002-language-policy.zh-TW.md) | 共同維護的內容一律英文，公開文件中英雙語 |
| [ADR-003](adr-003-exception-semantics.zh-TW.md) | 只有預期的 OAuth2 失敗會轉成失敗結果 |
| [ADR-004](adr-004-system-browser-loopback.zh-TW.md) | 桌面應用程式改由系統瀏覽器加 loopback 回呼登入 |
| [ADR-005](adr-005-web-sign-in-cookie.zh-TW.md) | 每次網頁登入各自保存在一個加密的 cookie |
| [ADR-006](adr-006-app-sign-in.zh-TW.md) | 行動應用程式直連 provider 登入，或透過自家後端中轉 |
| [ADR-007](adr-007-access-token-from-front-end.zh-TW.md) | 前端送來的 access token，要等 provider 說出它的 client 才回傳使用者（已由 ADR-011 取代） |
| [ADR-008](adr-008-generic-openid-connect-provider.zh-TW.md) | 以一個 options 型別登入任何 OpenID Connect provider |
| [ADR-009](adr-009-sign-in-with-apple.zh-TW.md) | Sign in with Apple 走網頁流程，client secret 由套件簽署 |
| [ADR-010](adr-010-breaking-changes-in-1-x-minors.zh-TW.md) | 1.x 的 minor 版本可以含破壞性變更，嚴格的語意化版本從 2.0 開始 |
| [ADR-011](adr-011-back-end-signs-in.zh-TW.md) | 應用程式有後端時由後端登入，桌面應用程式也一樣 |
| [ADR-012](adr-012-browser-sign-in.zh-TW.md) | 在瀏覽器裡執行的 .NET 透過 popup 登入；Google 換 code 需要 secret，改走 token flow |
| [ADR-013](adr-013-any-oauth2-provider.zh-TW.md) | 以一個 options 型別加上對應函式登入任何 OAuth2 provider，不開放繼承 |
| [ADR-014](adr-014-device-flow.zh-TW.md) | 以獨立的公開 client 用裝置代碼登入 |
| [ADR-015](adr-015-token-revocation.zh-TW.md) | 只在應用程式要求時撤銷 token，使用標準端點或 LINE 的端點 |
| [ADR-016](adr-016-token-session.zh-TW.md) | 以獨立的 token session 讓使用者保持登入，保存方式由應用程式決定 |
| [ADR-017](adr-017-callback-issuer.zh-TW.md) | 只有應用程式自行設定的 provider 才檢查導回的 issuer |
| [ADR-018](adr-018-client-source.zh-TW.md) | 執行期會變動的 client 向應用程式查詢，provider 變更後結束進行中的登入 |
