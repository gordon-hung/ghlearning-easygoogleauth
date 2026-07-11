# 自有 Access/Refresh Token 機制設計文件

- 日期：2026-07-11
- 專案：GHLearning-EasyGoogleAuth
- 前置文件：`docs/superpowers/specs/2026-07-11-google-auth-design.md`（原始 Google Token 直接重刷設計）
- 目的：調整既有登入架構——Google 登入之後不再保留/重刷 Google 自己的 access_token、refresh_token，改由應用程式自己簽發並管理一組 Access Token（15 分鐘）與 Refresh Token（1 天，階滑延長）

## 為什麼要調整

原始設計（見前置文件）示範的是「直接沿用 Google 核發的 Token 並呼叫 Google Token Endpoint 重刷」。這次調整後，Google 只用於一次性取得使用者身份（email/name/picture），登入之後的 Token 生命週期完全由應用程式自己掌控，不再依賴 Google 的 refresh_token 機制。若使用者的登入狀態（Refresh Token 邊界）過期或 Cookie 不存在，就必須重新走一次完整的 Google 登入流程。

## 範疇

僅涵蓋：
- 移除 Google access_token / refresh_token 的保存與重刷邏輯
- 新增應用程式自己核發的 Access Token（15 分鐘，過期靜默重刷）
- 沿用 ASP.NET Core Cookie 驗證本身的機制作為「Refresh Token」邊界（1 天，階滑延長）
- 首頁展示自有 Access Token 到期時間、手動重刷按鈕改為重新核發自有 Access Token

不涵蓋：
- 呼叫任何 Google API（維持原設計範疇）
- 伺服器端 Session Store / 資料庫 / 分散式快取
- 自己簽發 JWT 或做簽章驗證（已評估後排除，見下方「考慮過的替代方案」）

## 考慮過的替代方案

- **伺服器端 Session Store**（Cookie 只存 Session ID，Token 狀態存在記憶體/快取）：更接近正式產品作法，但違反專案「不使用資料庫/分散式快取」的限制，對學習專案而言過度複雜，故不採用
- **自簽 JWT**（HMAC 簽章、含 iat/exp claims）：可學習 JWT 簽發/驗證細節，但這個 Token 從頭到尾不會離開伺服器/Cookie 邊界，簽章驗證這一步沒有實質效益，複雜度不成比例，故不採用
- **採用方案**：完全借用 ASP.NET Core Cookie 驗證本身的機制——外層 Cookie 即是「Refresh Token」，內層自訂 `AuthenticationProperties` 存一組「Access Token」，不需要額外儲存或簽章機制

## 架構與元件異動

### 移除

- `src/EasyGoogleAuth.Web/Services/GoogleTokenRefreshService.cs`
- `src/EasyGoogleAuth.Web/Services/GoogleTokenRefreshResult.cs`
- `tests/EasyGoogleAuth.Web.Tests/Services/GoogleTokenRefreshServiceTests.cs`
- `Program.cs` 中的 `options.SaveTokens = true`、`options.AccessType = "offline"`、`options.Events.OnRedirectToAuthorizationEndpoint`（prompt=consent 附加邏輯）

### 新增

- `src/EasyGoogleAuth.Web/Services/AppAccessTokenIssuer.cs`：純本地邏輯

```csharp
public static class AppAccessTokenIssuer
{
    public static readonly TimeSpan AccessTokenLifetime = TimeSpan.FromMinutes(15);

    public static (string Token, DateTimeOffset ExpiresAt) Issue(DateTimeOffset now)
    {
        var token = Guid.NewGuid().ToString("N");
        var expiresAt = now.Add(AccessTokenLifetime);
        return (token, expiresAt);
    }
}
```

不呼叫任何外部服務、不需要 DI 注入依賴。

### 修改

- `TokenRefreshCookieEvents` → 更名為 `AppTokenCookieEvents`：
  - 新增覆寫 `OnSigningIn(CookieSigningInContext context)`：Google 登入成功、Cookie 即將簽發當下呼叫 `AppAccessTokenIssuer.Issue(DateTimeOffset.UtcNow)`，把 `app_access_token` / `app_access_token_expires_at` 寫入 `context.Properties`
  - 覆寫 `ValidatePrincipal(CookieValidatePrincipalContext context)`：讀出 `app_access_token_expires_at`，用既有的 `TokenExpiryEvaluator.ShouldRefresh(expiresAt, now, TimeSpan.Zero)`（threshold 設為零，即「已過期才重刷」）判斷是否需要重新核發；需要的話呼叫 `AppAccessTokenIssuer.Issue()`，更新 `context.Properties`，設定 `context.ShouldRenew = true`。因為是自己核發，不會失敗，移除原本呼叫 Google 失敗時的 `RejectPrincipal()` / 強制登出分支
- `Program.cs`：
  - `AddCookie` 加上 `options.ExpireTimeSpan = TimeSpan.FromDays(1);` 與 `options.SlidingExpiration = true;`（這就是「Refresh Token」的 1 天階滑機制）
  - `AddGoogle` 移除 `SaveTokens`、`AccessType`、`OnRedirectToAuthorizationEndpoint`，僅保留 `ClientId`/`ClientSecret`/`Scope`（`profile`、`email`）設定
  - 移除 `AddHttpClient<GoogleTokenRefreshService>()`，改為 `AddScoped<AppTokenCookieEvents>()`（原本 `TokenRefreshCookieEvents` 的註冊也一併更名）
- `HomeController.RefreshToken`：改為讀取目前 Cookie，呼叫 `AppAccessTokenIssuer.Issue(DateTimeOffset.UtcNow)` 重新核發，更新 `AuthenticationProperties` 後 `SignInAsync`，不再依賴任何 Token 重刷服務
- `Models/HomeIndexViewModel.cs`：`ExpiresAt` 改讀 `app_access_token_expires_at`（而非原本 Google 的 `expires_at`）
- `Views/Home/Index.cshtml`：文字調整為「Access Token 到期時間」（概念上為自有 Token，UI 結構不變）

## 登入流程（更新後）

1. 使用者造訪受保護頁面 → 未登入 → 導向 `/Account/Login`
2. 點擊「使用 Google 登入」→ `Challenge("Google")` → 導向 Google 同意畫面（僅 `openid profile email` scope，不再附加 `access_type=offline`、`prompt=consent`）
3. Google 導回 `/signin-google`，OAuth Handler 取得使用者身份，呼叫 Cookie Handler `SignInAsync`
4. `AppTokenCookieEvents.OnSigningIn` 核發自有 Access Token（15 分鐘）寫入 `AuthenticationProperties`
5. Cookie 簽發（`ExpireTimeSpan=1天`、`SlidingExpiration=true`），導回原頁面

## Access Token 自動重刷流程

1. 每個後續請求觸發 `ValidatePrincipal`
2. 讀出 `app_access_token_expires_at`，若已過期（`TokenExpiryEvaluator.ShouldRefresh(expiresAt, now, TimeSpan.Zero)` 為 `true`）→ 呼叫 `AppAccessTokenIssuer.Issue()` 產生新 Token 與新到期時間
3. 更新 `context.Properties`，`context.ShouldRenew = true` → Cookie Middleware 自動重新簽發 Cookie
4. 因為是自己核發，這一步不會失敗，不需要登出分支

## Refresh Token 邊界（1 天）/ 重新登入流程

- Cookie 本身即代表「Refresh Token」，`SlidingExpiration=true` 讓使用者只要在 1 天內有任何請求就會自動延長有效期
- 若 1 天內完全沒有請求（Cookie 過期）或 Cookie 不存在（例如使用者清除瀏覽器資料）→ ASP.NET Core Cookie 驗證自然判定未通過 → `[Authorize]` 導向 `/Account/Login` → 使用者需重新跑一次完整的 Google 登入流程取得新身份

## 手動重刷（學習用按鈕）

首頁按鈕 POST 到 `/Home/RefreshToken`：
1. 讀取目前 Cookie 的 `AuthenticationProperties`
2. 呼叫 `AppAccessTokenIssuer.Issue(DateTimeOffset.UtcNow)` 立即重新核發（不檢查是否已到期）
3. 更新 `app_access_token` / `app_access_token_expires_at`，重新 `SignInAsync`
4. 導回首頁，顯示更新後的到期時間

## 錯誤處理

- 因為 Access Token 重刷是本地邏輯、不呼叫外部服務，沒有「重刷失敗」的分支需要處理
- Refresh Token 邊界（Cookie 1 天過期或不存在）由 ASP.NET Core 框架本身處理，`[Authorize]` 自動導向登入頁，不需額外程式碼

## 測試策略

- `AppAccessTokenIssuer`：xUnit 測試驗證回傳的 token 為非空字串、`ExpiresAt` 等於輸入 `now + 15 分鐘`
- `TokenExpiryEvaluator`：既有測試維持不變，新增涵蓋 `threshold = TimeSpan.Zero` 情境的測試：剩餘時間剛好為零（尚未真正超過）時不觸發、剩餘時間為負數（已超過到期時間）時才觸發重刷
- 端對端手動驗證：登入 → 觀察 Access Token 15 分鐘倒數與自動重刷 → 點擊手動重刷按鈕確認立即換發新到期時間 → 清除瀏覽器 Cookie 後重新造訪確認被導向登入頁、需重新走 Google 流程
