# Google 第三方認證登入設計文件

- 日期：2026-07-11
- 專案：GHLearning-EasyGoogleAuth
- 目的：學習用專案，示範 ASP.NET Core (.NET 10) 上的 Google OAuth 登入、Access Token 生命週期管理與 Refresh Token 自動/手動重刷行為

## 範疇

僅涵蓋：
- 使用 Google 帳號登入（OpenID Connect 身份識別，不呼叫其他 Google API）
- Access Token / Refresh Token 的伺服器端儲存、過期判斷、自動重刷
- 首頁展示使用者資訊與 Token 到期時間、提供手動重刷按鈕
- 登出

不涵蓋：
- 呼叫 Google Drive / Calendar / Gmail 等其他 Google API
- 多使用者持久化資料庫、分散式快取（Redis 等）
- 水平擴充、多台伺服器共用登入狀態

## 技術棧

- ASP.NET Core 10 MVC（Controller + View）
- `Microsoft.AspNetCore.Authentication.Cookies`：主要登入態（SignInScheme）
- `Microsoft.AspNetCore.Authentication.Google`：OAuth Handler，負責與 Google 交換授權碼、取得使用者資訊

## 架構與元件

### 關鍵設定（Program.cs）

```csharp
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.EventsType = typeof(TokenRefreshCookieEvents);
        options.LoginPath = "/Account/Login";
    })
    .AddGoogle(options =>
    {
        options.ClientId = configuration["Authentication:Google:ClientId"]!;
        options.ClientSecret = configuration["Authentication:Google:ClientSecret"]!;
        options.SaveTokens = true;
        options.AccessType = "offline";
        options.Events.OnRedirectToAuthorizationEndpoint = context =>
        {
            context.RedirectUri += "&prompt=consent";
            return Task.CompletedTask;
        };
    });

builder.Services.AddTransient<TokenRefreshCookieEvents>();
builder.Services.AddHttpClient<GoogleTokenRefreshService>();
```

- `SaveTokens = true`：登入成功後，`access_token`、`refresh_token`、`expires_at` 會自動存入驗證 Cookie 的 `AuthenticationProperties.Items`
- `AccessType = "offline"` + callback 附加 `prompt=consent`：確保 Google 每次登入都核發 `refresh_token`（Google 預設只在使用者第一次同意授權時給予 refresh_token，之後除非強制 `prompt=consent` 否則不會再給）

### 元件職責

| 元件 | 職責 |
|---|---|
| `Program.cs` | 設定 Cookie + Google 驗證，掛載自訂 Cookie Events 與 HttpClient |
| `TokenRefreshCookieEvents`（繼承 `CookieAuthenticationEvents`） | 覆寫 `ValidatePrincipal`：每次請求驗證 Cookie 時檢查 Token 是否即將過期，觸發自動重刷或強制登出 |
| `GoogleTokenRefreshService` | 封裝 `HttpClient`，直接 POST `https://oauth2.googleapis.com/token`（`grant_type=refresh_token`）換發新 Access Token。刻意手刻 HTTP 呼叫而非使用 Google 官方 SDK（`Google.Apis.Auth`），讓學習者能直接看到 Token Refresh 的原始 HTTP request/response 內容 |
| `AccountController` | `Login`（觸發 `Challenge("Google")`）、`Logout`（`SignOutAsync` 清除 Cookie） |
| `HomeController` | `Index`（受保護首頁，顯示使用者資訊 + Token 到期時間）、`RefreshToken`（手動觸發重刷按鈕的 Action） |

### 專案結構

```
/src
  EasyGoogleAuth.Web/
    Program.cs
    appsettings.json          # 不含機密，Client Secret 走 User Secrets
    Controllers/
      AccountController.cs    # Login / Logout
      HomeController.cs       # Index（受保護）/ RefreshToken（手動重刷）
    Services/
      GoogleTokenRefreshService.cs
      TokenRefreshCookieEvents.cs
    Views/
      Account/Login.cshtml
      Home/Index.cshtml
      Shared/_Layout.cshtml
```

## 登入流程

1. 使用者造訪受保護頁面（`Home/Index`）→ 未登入 → 導向 `/Account/Login`
2. Login 頁面按下「使用 Google 登入」→ 觸發 `Challenge("Google")`
3. 導向 Google 同意畫面（帶 `access_type=offline&prompt=consent`）
4. Google 導回 `/signin-google`（callback），帶授權碼
5. Google OAuth Handler 用授權碼換發 `access_token`/`refresh_token`，並呼叫 userinfo endpoint 取得使用者基本資料（姓名、Email、頭像）
6. `SaveTokens=true` 自動把三個 Token 值存入 Cookie 的 `AuthenticationProperties`，簽發驗證 Cookie，導回原本要造訪的頁面

## Token 重刷流程（自動）

1. 每個後續請求經過 Cookie Middleware 時觸發 `OnValidatePrincipal`
2. 從 `AuthenticationProperties` 讀出 `expires_at`
3. 若距離過期時間 < 5 分鐘（可設定的門檻值，`TokenRefreshCookieEvents` 建構時注入）→ 呼叫 `GoogleTokenRefreshService` 用 `refresh_token` 換發新的 `access_token`/`expires_at`
4. 換發成功 → 更新 `AuthenticationProperties`，設定 `context.ShouldRenew = true` 讓 Cookie 帶著新 Token 重新簽發
5. 換發失敗（如 Google 回傳 `invalid_grant`，代表 refresh_token 已被撤銷）→ `context.RejectPrincipal()` + 強制登出，導回登入頁

## 手動重刷（學習用按鈕）

首頁按鈕 POST 到 `/Home/RefreshToken`：
1. 讀取目前 Cookie 中的 Token（透過 `HttpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme)`）
2. 呼叫同一個 `GoogleTokenRefreshService` 換發新 Token
3. 重新 `SignInAsync` 寫回新 Token
4. 導回首頁，顯示更新後的到期時間

此按鈕讓學習者可以直接觀察 Token 生命週期，不必等待自動門檻觸發。

## 錯誤處理

- Token Endpoint 呼叫失敗（網路錯誤或 Google 回傳 `invalid_grant`）→ 記錄 log，強制登出使用者，導回登入頁
- **已知限制**：多個平行請求可能在到期臨界點同時各自觸發一次重刷（未實作分散式鎖）。Google 允許同一個 `refresh_token` 重複換發 `access_token`，不會因此被吊銷，僅多消耗一次 API 呼叫。此為學習專案可接受的簡化，不在本次範疇內處理

## 測試策略

- 端對端 Google 登入流程涉及外部服務，無法自動化，採手動驗證：登入 → 縮短過期門檻觀察自動重刷 → 點擊手動重刷按鈕確認 Token 到期時間更新 → 登出確認 Cookie 清除
- `GoogleTokenRefreshService` 的 HTTP 呼叫邏輯：用假的 `HttpMessageHandler`（如 `Moq` 或手刻 `DelegatingHandler`）撰寫 xUnit 單元測試，驗證 request body 組成（`grant_type`、`client_id`、`refresh_token` 參數）與錯誤分支（如 `invalid_grant` 時拋出的例外/結果）
- Token 過期門檻判斷邏輯：抽成獨立可測試的純函式（輸入 `expires_at` 與 `now`，輸出是否該重刷），用 xUnit 驗證邊界情況（剛好等於門檻、已過期、尚未接近門檻）

## 設定與必要條件

- 需先在 [Google Cloud Console](https://console.cloud.google.com/) 建立 OAuth 2.0 用戶端 ID（應用程式類型：網頁應用程式），設定 Authorized redirect URI 為 `https://localhost:{port}/signin-google`
- `ClientId` / `ClientSecret` 存於 `dotnet user-secrets`，不提交至 git（README 會附設定步驟）
