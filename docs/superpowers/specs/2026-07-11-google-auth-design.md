# Google 第三方認證登入設計文件

- 日期：2026-07-11
- 專案：GHLearning-EasyGoogleAuth
- 目的：學習用專案，示範 ASP.NET Core (.NET 10) 上的 Google OAuth 登入，以及應用程式自己核發、管理 Access Token 與 Refresh Token 的生命週期

## 範疇

僅涵蓋：
- 使用 Google 帳號登入，Google 僅用於一次性取得使用者身份（OpenID Connect：email/name/picture），不用於後續任何 API 呼叫
- 登入之後，由應用程式自己核發並管理一組 Access Token（短效期，過期自動靜默重刷）與 Refresh Token（透過 ASP.NET Core Cookie 驗證本身的過期機制，使用者活動時階滑延長）
- 首頁展示使用者資訊、Access Token 到期時間、手動重刷按鈕
- 登出

不涵蓋：
- 呼叫 Google Drive / Calendar / Gmail 等其他 Google API（因此不需要 Google 的 `access_type=offline`、`prompt=consent`、`refresh_token`）
- 伺服器端 Session Store / 資料庫 / 分散式快取
- 自己簽發 JWT 或做簽章驗證（Token 只存在於伺服器加密的 Cookie 內，不會離開伺服器邊界，簽章驗證沒有實質效益，複雜度不成比例）

## 技術棧

- ASP.NET Core 10 MVC（Controller + View）
- `Microsoft.AspNetCore.Authentication.Cookies`：主要登入態（SignInScheme），同時也是「Refresh Token」的邊界
- `Microsoft.AspNetCore.Authentication.Google`：OAuth Handler，只用來跟 Google 交換一次性的使用者身份

## 架構與元件

### Token 生命週期模型

| 角色 | 實作方式 | 效期 |
|---|---|---|
| Access Token | 應用程式自己核發（`AppAccessTokenIssuer`），存於 Cookie 的 `AuthenticationProperties` | `AppAccessTokenIssuer.AccessTokenLifetime`（設計建議值 15 分鐘；目前程式碼為方便手動測試暫調為 1 分鐘） |
| Refresh Token | 直接沿用 ASP.NET Core Cookie 驗證本身的過期機制，不另外實作 | `CookieAuthenticationOptions.ExpireTimeSpan`（設計建議值 1 天、`SlidingExpiration=true`；目前程式碼暫調為 5 分鐘方便測試） |

Access Token 過期只代表「該靜默重新核發一個新的」，不影響登入狀態；Refresh Token 邊界（Cookie 本身）過期或不存在，才代表使用者必須重新走一次完整的 Google 登入流程。

### 考慮過的替代方案

- **保留並重刷 Google 自己核發的 access_token/refresh_token**：曾經採用過這個做法（呼叫 Google Token Endpoint 換發），但因為本專案不需要呼叫任何 Google API，保留 Google 的 refresh_token 只是徒增依賴（需要 `access_type=offline`、`prompt=consent`），故改為現行設計
- **伺服器端 Session Store**（Cookie 只存 Session ID，Token 狀態存在記憶體/快取）：更接近正式產品作法，但需要資料庫或分散式快取，對學習專案而言過度複雜，不採用
- **自簽 JWT**（HMAC 簽章、含 iat/exp claims）：可學習 JWT 簽發/驗證細節，但這個 Token 從頭到尾不會離開伺服器/Cookie 邊界，簽章驗證這一步沒有實質效益，不採用

### 元件職責

| 元件 | 檔案 | 職責 |
|---|---|---|
| `Program.cs` | `src/GHLearning.GoogleAuthSample.Web/Program.cs` | 設定 Cookie 驗證（`ExpireTimeSpan`、`SlidingExpiration`、`EventsType`）與 Google OAuth Handler（`ClientId`/`ClientSecret`/`Scope`），不設定 `SaveTokens`、`AccessType`、consent 相關參數 |
| `AppAccessTokenIssuer` | `src/GHLearning.GoogleAuthSample.Web/Services/AppAccessTokenIssuer.cs` | 純本地邏輯，`Issue(DateTimeOffset now) -> (string Token, DateTimeOffset ExpiresAt)`，產生隨機字串與到期時間，不呼叫任何外部服務 |
| `TokenExpiryEvaluator` | `src/GHLearning.GoogleAuthSample.Web/Services/TokenExpiryEvaluator.cs` | 純本地邏輯，`ShouldRefresh(expiresAt, now, threshold) -> bool`，判斷是否需要重新核發 |
| `AppTokenCookieEvents` | `src/GHLearning.GoogleAuthSample.Web/Services/AppTokenCookieEvents.cs` | 繼承 `CookieAuthenticationEvents`：`SigningIn` 於登入當下核發初始 Access Token；`ValidatePrincipal` 於每次請求檢查是否過期，過期就靜默重新核發（`threshold = TimeSpan.Zero`，即「已過期才重刷」） |
| `AccountController` | `src/GHLearning.GoogleAuthSample.Web/Controllers/AccountController.cs` | `Login`（顯示登入頁）、`GoogleLogin`（觸發 `Challenge(GoogleDefaults.AuthenticationScheme)`）、`Logout` |
| `HomeController` | `src/GHLearning.GoogleAuthSample.Web/Controllers/HomeController.cs` | `[Authorize]` 保護的 `Index`（顯示使用者資訊與 Access Token 到期時間）、`RefreshToken`（手動立即重新核發）、`Error` |
| `HomeIndexViewModel` | `src/GHLearning.GoogleAuthSample.Web/Models/HomeIndexViewModel.cs` | 從 `AuthenticateResult` 組出畫面用的姓名/Email/頭像/到期時間 |

### 專案結構

```
/src
  GHLearning.GoogleAuthSample.Web/
    Program.cs
    appsettings.json          # 不含真實機密，Client Secret 走 User Secrets
    Controllers/
      AccountController.cs    # Login / GoogleLogin / Logout
      HomeController.cs       # Index（受保護）/ RefreshToken（手動重刷）/ Error
    Models/
      HomeIndexViewModel.cs
    Services/
      AppAccessTokenIssuer.cs
      AppTokenCookieEvents.cs
      TokenExpiryEvaluator.cs
    Views/
      Account/Login.cshtml
      Home/Index.cshtml
      Shared/_Layout.cshtml
/tests
  GHLearning.GoogleAuthSample.Web.Tests/
    Services/
      AppAccessTokenIssuerTests.cs
      TokenExpiryEvaluatorTests.cs
```

## 登入流程

1. 使用者造訪受保護頁面 → 未登入 → 導向 `/Account/Login`
2. 點擊「使用 Google 登入」→ `Challenge("Google")` → 導向 Google 同意畫面（僅 `openid profile email` scope）
3. Google 導回 `/signin-google`，OAuth Handler 取得使用者身份（姓名、Email、頭像），呼叫 Cookie Handler `SignInAsync`
4. `AppTokenCookieEvents.SigningIn` 被觸發，核發初始 Access Token 寫入 `AuthenticationProperties`（鍵名 `app_access_token` / `app_access_token_expires_at`）
5. Cookie 簽發（`ExpireTimeSpan`、`SlidingExpiration=true`），導回原頁面

## Access Token 自動重刷流程

1. 每個後續請求觸發 `ValidatePrincipal`
2. 讀出 `app_access_token_expires_at`，用 `TokenExpiryEvaluator.ShouldRefresh(expiresAt, now, TimeSpan.Zero)` 判斷是否已過期
3. 已過期 → 呼叫 `AppAccessTokenIssuer.Issue()` 產生新 Token 與新到期時間，更新 `AuthenticationProperties`，`context.ShouldRenew = true` 讓 Cookie Middleware 自動重新簽發
4. 因為是自己核發、不呼叫外部服務，這一步不會失敗，不需要登出/錯誤分支

## Refresh Token 邊界 / 重新登入流程

- Cookie 本身即代表「Refresh Token」，`SlidingExpiration=true` 讓使用者只要在效期內有任何請求就會自動延長
- 若效期內完全沒有請求（Cookie 過期）或 Cookie 不存在（例如清除瀏覽器資料）→ ASP.NET Core Cookie 驗證自然判定未通過 → `[Authorize]` 導向 `/Account/Login` → 使用者需重新跑一次完整的 Google 登入流程取得新身份

## 手動重刷（學習用按鈕）

首頁按鈕 POST 到 `/Home/RefreshToken`：讀取目前 Cookie 的 `AuthenticationProperties` → 呼叫 `AppAccessTokenIssuer.Issue()` 立即重新核發（不檢查是否已到期）→ 更新後 `SignInAsync` → 導回首頁顯示新的到期時間。方便直接觀察 Token 生命週期，不必等待自動門檻觸發。

## 錯誤處理

- Access Token 重刷是純本地邏輯，不呼叫外部服務，沒有失敗分支需要處理
- Refresh Token 邊界（Cookie 過期或不存在）由 ASP.NET Core 框架本身處理，`[Authorize]` 自動導向登入頁

## 已知限制與實作備忘

- **`appsettings.json` 的 `Google:ClientId`/`Google:ClientSecret` 不可為空字串**：`AddGoogle()` 底層的 `OAuthOptions.Validate()` 會在每一個請求進入 `AuthenticationMiddleware` 時被觸發（不只是觸發 Google 登入時），空字串會拋出 `ArgumentException`，導致整站任何路徑都回傳 500。因此 `appsettings.json` 放的是非空白佔位字串（`REPLACE_WITH_GOOGLE_CLIENT_ID` / `REPLACE_WITH_GOOGLE_CLIENT_SECRET`），真實機密透過 `dotnet user-secrets` 或 `launchSettings.json` 的環境變數覆蓋
- Google Cloud Console 的「已授權的重新導向 URI」必須和瀏覽器實際造訪的網址（含 port）逐字元一致，否則會出現 `redirect_uri_mismatch`；本機的埠號請看 `src/GHLearning.GoogleAuthSample.Web/Properties/launchSettings.json`（此檔案不進版控，每台機器產生的埠號可能不同）
- 多個平行請求可能在 Access Token 到期臨界點同時各自觸發一次重刷（未實作分散式鎖），但因為是本地邏輯、成本極低，這是可接受的簡化

## 測試策略

- `AppAccessTokenIssuer`：xUnit 測試驗證回傳的 token 為非空字串、`ExpiresAt` 等於 `now + AccessTokenLifetime`、多次呼叫回傳不同 token
- `TokenExpiryEvaluator`：xUnit 測試涵蓋各種剩餘時間 vs threshold 的邊界情況，包含 `threshold = TimeSpan.Zero`（已過期才重刷）的情境
- `HomeIndexViewModel.FromAuthenticateResult`：手動建構 `AuthenticationTicket`/`AuthenticateResult` 驗證 claims 與 Token 到期時間的解析邏輯，不需要完整 HttpContext 或 DI 容器
- `AppTokenCookieEvents`：手動建構 `CookieSigningInContext`/`CookieValidatePrincipalContext` 驗證核發與重刷行為（因為實作不呼叫任何需要 `HttpContext.RequestServices` 解析服務的擴充方法，所以不需要完整的驗證管線或 mock 框架）
- 端對端手動驗證：登入 → 觀察 Access Token 到期倒數與自動重刷 → 點擊手動重刷按鈕確認立即換發新到期時間 → 清除瀏覽器 Cookie 或等待 Refresh 邊界過期後重新造訪，確認被導向登入頁、需重新走 Google 流程

## 設定與必要條件

- 需先在 [Google Cloud Console](https://console.cloud.google.com/) 建立 OAuth 2.0 用戶端 ID（應用程式類型：網頁應用程式），設定 Authorized redirect URI 為實際執行網址 + `/signin-google`
- `ClientId` / `ClientSecret` 存於 `dotnet user-secrets`，不提交至 git
