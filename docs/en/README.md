# Polhem.OAuth2 documentation

**English** | [繁體中文](../zh-TW/README.md)

Sign in to .NET applications with OAuth2 and OpenID Connect: desktop, console, .NET MAUI, the browser on WebAssembly,
ASP.NET Core and ASP.NET (System.Web).

Read two documents to set up a sign-in: the one for your [kind of application](#1-kinds-of-application), and the one for
the [account](#2-accounts) your users sign in with. The
[table of supported accounts](../../README.md#supported-accounts) shows which combinations work.

## 1. Kinds of application

If your application has a back end of its own, start with
[Applications with a back end](guides/separate-back-end.md), whatever its front end is.

| Document | What it covers |
|----------|----------------|
| [Desktop and console applications](guides/desktop.md) | Sign-in through the system browser on Windows, macOS and Linux, directly or through the back end |
| [.NET MAUI applications](guides/maui.md) | Sign-in on Android, iOS and Mac Catalyst, directly or through the back end |
| [.NET in the browser](guides/browser.md) | Sign-in through a popup from Avalonia.Browser and Blazor WebAssembly |
| [ASP.NET Core](guides/aspnetcore.md) | Registering a client for each provider, and the sign-in and callback endpoints |
| [ASP.NET (System.Web)](guides/aspnet-system-web.md) | The same sign-in for Web Forms and MVC on .NET Framework |
| [Other server frameworks](guides/other-server-frameworks.md) | Running the web sign-in with the core package alone |
| [Sign-in with a code on another device](guides/device-flow.md) | The device flow, for a terminal without a browser, a remote host or a television |
| [Applications with a back end](guides/separate-back-end.md) | Why the back end signs in, and how each kind of front end goes through it |

## 2. Accounts

Each document says what to register with the provider, which options to set, and what the result contains.

| Document | Accounts |
|----------|----------|
| [Google](providers/google.md) | Google accounts, and access tokens for Google APIs without signing the user in |
| [Facebook](providers/facebook.md) | Facebook accounts, through Facebook Login |
| [LINE](providers/line.md) | LINE accounts, through a LINE Login channel |
| [Microsoft Entra ID](providers/microsoft-entra-id.md) | Microsoft work, school and personal accounts |
| [Auth0](providers/auth0.md) | The users of an Auth0 tenant |
| [Okta](providers/okta.md) | The users of an Okta org |
| [GitHub](providers/github.md) | GitHub accounts, through a GitHub App or an OAuth App |
| [Sign in with Apple](providers/apple.md) | Apple Accounts |
| [Other OpenID Connect providers](providers/openid-connect.md) | Any provider that follows OpenID Connect, such as Keycloak or GitLab |
| [Other OAuth2 providers](providers/other-oauth2.md) | Any provider with OAuth2 but not OpenID Connect, such as Bitbucket Cloud |

## 3. Shared topics

| Document | What it covers |
|----------|----------------|
| [Options shared by every provider](guides/options.md) | The options type of each account, and the settings they have in common |
| [Results, tokens and errors](guides/results-and-errors.md) | What a sign-in returns, refreshing and revoking tokens, and which failures are returned rather than thrown |
| [Keeping users signed in](guides/keeping-users-signed-in.md) | Refreshing and storing tokens with `TokenSession`, and sending them with `HttpClient` |
| [Identifying users](guides/identifying-users.md) | Recognizing the same user again, and when an email address can be trusted |
| [Web applications: how a sign-in is kept](guides/web-sign-in-state.md) | The cookie that holds a sign-in in progress, and what it needs from the servers |

## 4. Samples and migration

| Document | What it covers |
|----------|----------------|
| [Samples](guides/samples.md) | The sample applications, and how to run them |
| [Migrating from Bee.OAuth2](guides/migrating-from-bee-oauth2.md) | What replaces each Bee.OAuth2 package and type |

## Elsewhere

- [API reference](https://docs.polhem.dev/polhem-oauth2/api): the public types of every package
- [Changelog](../../CHANGELOG.md)
- [Architecture decision records](../adr/README.md): the reasons behind the design
