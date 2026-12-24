# ghlearning-google-auth-sample

[![.NET](https://github.com/gordon-hung/ghlearning-google-auth-sample/actions/workflows/dotnet.yml/badge.svg)](https://github.com/gordon-hung/ghlearning-google-auth-sample/actions/workflows/dotnet.yml) [![Ask DeepWiki](https://deepwiki.com/badge.svg)](https://deepwiki.com/gordon-hung/ghlearning-google-auth-sample) [![codecov](https://codecov.io/gh/gordon-hung/ghlearning-google-auth-sample/graph/badge.svg?token=DdVkrafzsW)](https://codecov.io/gh/gordon-hung/ghlearning-google-auth-sample)

[English](README.md) | **繁體中文**

ASP.NET Core (.NET 11) MVC 專案，示範 Google OAuth 第三方登入。
Google 僅用於一次性取得使用者身份（email/name/picture），
登入之後由應用程式自己核發並管理 Token：

| Token | 說明 | 目前程式的效期 | 原始設計 |
|-------|------|----------------|----------|
| Access Token | 應用程式自行核發；過期後於下一次請求自動靜默重刷 | 1 分鐘 | 15 分鐘 |
| Refresh Token | 即驗證 Cookie 本身；使用者有活動時滑動延長 | 5 分鐘 | 1 天 |

Cookie 過期或不存在時，需重新走一次完整的 Google 登入流程。

> 目前刻意縮短效期，方便手動觀察重刷與過期行為。
> 若要調整，請修改 `src/GHLearning.GoogleAuthSample.Web/Services/AppAccessTokenIssuer.cs` 的 `AccessTokenLifetime`
> 與 `src/GHLearning.GoogleAuthSample.Web/Program.cs` 的 `ExpireTimeSpan`。

設計文件：[`docs/superpowers/specs/2026-07-11-google-auth-design.md`](docs/superpowers/specs/2026-07-11-google-auth-design.md)
實作計畫：[`docs/superpowers/plans/2026-07-11-google-auth-login.md`](docs/superpowers/plans/2026-07-11-google-auth-login.md)

## 建立 Google OAuth 用戶端

1. 前往 [Google Cloud Console](https://console.cloud.google.com/) 建立專案（若尚未建立）
2. 進入「API 和服務」→「憑證」→「建立憑證」→「OAuth 用戶端 ID」
3. 應用程式類型選擇「網頁應用程式」
4. 在「已授權的重新導向 URI」加入：`{你實際執行的網址}/signin-google`
   （實際網址請看 `src/GHLearning.GoogleAuthSample.Web/Properties/launchSettings.json` 的 `applicationUrl`，
   例如 `https://localhost:7252/signin-google`。此檔案不進版控，每台機器 / 每次重新 scaffold 產生的埠號可能不同，
   **必須和瀏覽器實際造訪的網址逐字元一致**，否則會出現 `redirect_uri_mismatch` 錯誤）
5. 建立完成後取得 `Client ID` 與 `Client Secret`

## 設定機密資訊（User Secrets）

於 `src/GHLearning.GoogleAuthSample.Web` 目錄下執行：

```bash
dotnet user-secrets init
dotnet user-secrets set "Google:ClientId" "<你的 Client ID>"
dotnet user-secrets set "Google:ClientSecret" "<你的 Client Secret>"
```

若尚未設定，`appsettings.json` 內建的佔位字串會讓專案仍可正常啟動與瀏覽，
只有實際觸發 Google 登入時才會因為用戶端不存在而失敗。

## 執行專案

```bash
dotnet run --project src/GHLearning.GoogleAuthSample.Web
```

瀏覽器造訪主控台顯示的網址，會自動導向登入頁。

## 執行測試

```bash
dotnet test
```
