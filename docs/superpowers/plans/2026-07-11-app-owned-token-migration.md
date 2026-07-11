# 自有 Access/Refresh Token 機制遷移 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 把現有「保留並重刷 Google 自己 Token」的架構，改成「Google 只用來一次性取得身份，之後由應用程式自己核發並管理 Access Token（15 分鐘）與 Refresh Token（Cookie 1 天階滑）」。

**Architecture:** 移除 `GoogleTokenRefreshService` 對 Google Token Endpoint 的呼叫，新增純本地邏輯 `AppAccessTokenIssuer` 核發自有 Token；`TokenRefreshCookieEvents` 更名為 `AppTokenCookieEvents`，新增 `OnSigningIn` 於登入當下核發初始 Token、`ValidatePrincipal` 於過期時靜默重新核發；Cookie 本身的 `ExpireTimeSpan=1天`、`SlidingExpiration=true` 作為 Refresh Token 邊界。

**Tech Stack:** ASP.NET Core 10 MVC（既有專案）、xUnit

## Global Constraints

- Access Token 有效期：15 分鐘（`AppAccessTokenIssuer.AccessTokenLifetime`）
- Refresh Token 邊界：Cookie `ExpireTimeSpan = TimeSpan.FromDays(1)`、`SlidingExpiration = true`（使用者有活動即延長）
- Access Token 重刷完全是本地邏輯，不呼叫任何外部服務（Google 或其他），不會失敗，因此不需要登出/失敗分支
- 不再保存或使用 Google 自己核發的 `access_token`/`refresh_token`（移除 `SaveTokens`、`AccessType=offline`、`prompt=consent`）
- 沿用既有的 `TokenExpiryEvaluator.ShouldRefresh(expiresAt, now, threshold)`（`threshold=TimeSpan.Zero` 代表「已過期才重刷」），不新增判斷邏輯
- Cookie 內用 `AuthenticationProperties` 的 Token 儲存機制（`StoreTokens`/`GetTokenValue`/`UpdateTokenValue`）存放自有 Token，不使用資料庫或分散式快取
- 每個任務結束時 `dotnet build` 與 `dotnet test` 都必須成功

---

## Task 1: AppAccessTokenIssuer（自有 Token 核發邏輯）

**Files:**
- Create: `src/EasyGoogleAuth.Web/Services/AppAccessTokenIssuer.cs`
- Test: `tests/EasyGoogleAuth.Web.Tests/Services/AppAccessTokenIssuerTests.cs`

**Interfaces:**
- Consumes: 無
- Produces: `AppAccessTokenIssuer.Issue(DateTimeOffset now) -> (string Token, DateTimeOffset ExpiresAt)`、`AppAccessTokenIssuer.AccessTokenLifetime`（`TimeSpan`，值為 15 分鐘），供 Task 3（`HomeController`）與 Task 4（`AppTokenCookieEvents`）使用

- [ ] **Step 1: 寫失敗測試**

Create `tests/EasyGoogleAuth.Web.Tests/Services/AppAccessTokenIssuerTests.cs`：

```csharp
using System;
using EasyGoogleAuth.Web.Services;
using Xunit;

namespace EasyGoogleAuth.Web.Tests.Services;

public class AppAccessTokenIssuerTests
{
    [Fact]
    public void Issue_ReturnsNonEmptyToken()
    {
        var now = DateTimeOffset.UtcNow;

        var (token, _) = AppAccessTokenIssuer.Issue(now);

        Assert.False(string.IsNullOrWhiteSpace(token));
    }

    [Fact]
    public void Issue_ReturnsExpiresAt15MinutesAfterNow()
    {
        var now = DateTimeOffset.UtcNow;

        var (_, expiresAt) = AppAccessTokenIssuer.Issue(now);

        Assert.Equal(now.AddMinutes(15), expiresAt);
    }

    [Fact]
    public void Issue_ReturnsDifferentTokensOnEachCall()
    {
        var now = DateTimeOffset.UtcNow;

        var (firstToken, _) = AppAccessTokenIssuer.Issue(now);
        var (secondToken, _) = AppAccessTokenIssuer.Issue(now);

        Assert.NotEqual(firstToken, secondToken);
    }
}
```

- [ ] **Step 2: 執行測試確認失敗**

Run: `dotnet test --filter AppAccessTokenIssuerTests`
Expected: FAIL（編譯錯誤，因為 `AppAccessTokenIssuer` 尚未存在）

- [ ] **Step 3: 實作 AppAccessTokenIssuer**

Create `src/EasyGoogleAuth.Web/Services/AppAccessTokenIssuer.cs`：

```csharp
namespace EasyGoogleAuth.Web.Services;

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

- [ ] **Step 4: 執行測試確認通過**

Run: `dotnet test --filter AppAccessTokenIssuerTests`
Expected: 3 個測試全部 `Passed!`

- [ ] **Step 5: Commit**

```bash
git add src/EasyGoogleAuth.Web/Services/AppAccessTokenIssuer.cs tests/EasyGoogleAuth.Web.Tests/Services/AppAccessTokenIssuerTests.cs
git commit -m "feat: 新增 AppAccessTokenIssuer 核發應用程式自有 Access Token"
```

---

## Task 2: TokenExpiryEvaluator 補上 threshold=Zero 情境測試

**Files:**
- Modify: `tests/EasyGoogleAuth.Web.Tests/Services/TokenExpiryEvaluatorTests.cs`

**Interfaces:**
- Consumes: `TokenExpiryEvaluator.ShouldRefresh(DateTimeOffset? expiresAt, DateTimeOffset now, TimeSpan threshold)`（既有，`src/EasyGoogleAuth.Web/Services/TokenExpiryEvaluator.cs`，本任務不修改其實作）
- Produces: 無新介面，純粹補測試涵蓋率

> 這個函式本身已經是通用邏輯（`expiresAt.Value - now < threshold`），`threshold = TimeSpan.Zero` 這個情境理論上早已被正確處理，因此以下測試預期會**直接通過**，屬於補強測試涵蓋率／防止未來回歸，而非修 bug。

- [ ] **Step 1: 新增測試案例**

Modify `tests/EasyGoogleAuth.Web.Tests/Services/TokenExpiryEvaluatorTests.cs`，在最後一個 `[Fact]` 方法後面加入：

```csharp

    [Fact]
    public void ShouldRefresh_ReturnsFalse_WhenThresholdIsZeroAndNotYetExpired()
    {
        var now = DateTimeOffset.UtcNow;
        var expiresAt = now;

        var result = TokenExpiryEvaluator.ShouldRefresh(expiresAt, now, TimeSpan.Zero);

        Assert.False(result);
    }

    [Fact]
    public void ShouldRefresh_ReturnsTrue_WhenThresholdIsZeroAndAlreadyExpired()
    {
        var now = DateTimeOffset.UtcNow;
        var expiresAt = now.AddSeconds(-1);

        var result = TokenExpiryEvaluator.ShouldRefresh(expiresAt, now, TimeSpan.Zero);

        Assert.True(result);
    }
```

- [ ] **Step 2: 執行測試確認通過**

Run: `dotnet test --filter TokenExpiryEvaluatorTests`
Expected: 7 個測試（原本 5 個 + 新增 2 個）全部 `Passed!`

- [ ] **Step 3: Commit**

```bash
git add tests/EasyGoogleAuth.Web.Tests/Services/TokenExpiryEvaluatorTests.cs
git commit -m "test: 補上 TokenExpiryEvaluator 於 threshold=Zero 情境的測試"
```

---

## Task 3: HomeController / HomeIndexViewModel 改用自有 Token

**Files:**
- Modify: `src/EasyGoogleAuth.Web/Models/HomeIndexViewModel.cs`
- Modify: `src/EasyGoogleAuth.Web/Controllers/HomeController.cs`

**Interfaces:**
- Consumes: `AppAccessTokenIssuer.Issue(DateTimeOffset now)`（Task 1）
- Produces: `HomeController` 不再依賴 `GoogleTokenRefreshService`（移除建構子注入），改用 Cookie Token 鍵名 `app_access_token` / `app_access_token_expires_at`，供 Task 4 的 `AppTokenCookieEvents` 共用同一組鍵名

> 此任務執行完後，`GoogleTokenRefreshService` 仍存在於專案中（尚未刪除，留到 Task 4），但已經沒有任何程式碼引用它。由於 Program.cs 目前仍是 `SaveTokens=true` 的舊設定，這組新鍵名 (`app_access_token_expires_at`) 在這個任務完成當下還讀不到值（首頁會顯示「未知」），這是預期的過渡狀態，會在 Task 4 補上核發邏輯後完整運作。

- [ ] **Step 1: 修改 HomeIndexViewModel 讀取新鍵名**

Replace `src/EasyGoogleAuth.Web/Models/HomeIndexViewModel.cs` 全部內容為：

```csharp
using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;

namespace EasyGoogleAuth.Web.Models;

public class HomeIndexViewModel
{
    public string? Name { get; init; }
    public string? Email { get; init; }
    public string? PictureUrl { get; init; }
    public DateTimeOffset? ExpiresAt { get; init; }

    public static HomeIndexViewModel FromAuthenticateResult(AuthenticateResult authenticateResult)
    {
        var principal = authenticateResult.Principal;
        var expiresAtValue = authenticateResult.Properties?.GetTokenValue("app_access_token_expires_at");

        DateTimeOffset? expiresAt = null;
        if (expiresAtValue is not null &&
            DateTimeOffset.TryParse(expiresAtValue, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed))
        {
            expiresAt = parsed;
        }

        return new HomeIndexViewModel
        {
            Name = principal?.FindFirst(ClaimTypes.Name)?.Value,
            Email = principal?.FindFirst(ClaimTypes.Email)?.Value,
            PictureUrl = principal?.FindFirst("urn:google:picture")?.Value,
            ExpiresAt = expiresAt
        };
    }
}
```

- [ ] **Step 2: 修改 HomeController 改用 AppAccessTokenIssuer**

Replace `src/EasyGoogleAuth.Web/Controllers/HomeController.cs` 全部內容為：

```csharp
using System.Diagnostics;
using System.Globalization;
using EasyGoogleAuth.Web.Models;
using EasyGoogleAuth.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EasyGoogleAuth.Web.Controllers;

[Authorize]
public class HomeController : Controller
{
    public async Task<IActionResult> Index()
    {
        var authenticateResult = await HttpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        var model = HomeIndexViewModel.FromAuthenticateResult(authenticateResult);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RefreshToken()
    {
        var authenticateResult = await HttpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        var properties = authenticateResult.Properties;

        if (properties is not null)
        {
            var (token, expiresAt) = AppAccessTokenIssuer.Issue(DateTimeOffset.UtcNow);
            properties.UpdateTokenValue("app_access_token", token);
            properties.UpdateTokenValue(
                "app_access_token_expires_at",
                expiresAt.ToString("o", CultureInfo.InvariantCulture));

            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                authenticateResult.Principal!,
                properties);
        }

        return RedirectToAction("Index");
    }

    [AllowAnonymous]
    [Route("/Home/Error")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
```

- [ ] **Step 3: 執行完整建置與測試確認成功**

Run: `dotnet build`
Expected: `Build succeeded.`，0 個警告、0 個錯誤

Run: `dotnet test`
Expected: 12 個測試全部 `Passed!`（此任務不新增測試；累計為 Task 1 的 `AppAccessTokenIssuerTests` 3 個 + Task 2 結束時的 `TokenExpiryEvaluatorTests` 7 個 + 尚未刪除的 `GoogleTokenRefreshServiceTests` 2 個）

- [ ] **Step 4: Commit**

```bash
git add src/EasyGoogleAuth.Web/Models/HomeIndexViewModel.cs src/EasyGoogleAuth.Web/Controllers/HomeController.cs
git commit -m "refactor: HomeController/HomeIndexViewModel 改用 AppAccessTokenIssuer 與自有 Token 鍵名"
```

---

## Task 4: AppTokenCookieEvents（取代 TokenRefreshCookieEvents）與移除 Google Token 重刷程式碼

**Files:**
- Create: `src/EasyGoogleAuth.Web/Services/AppTokenCookieEvents.cs`
- Delete: `src/EasyGoogleAuth.Web/Services/TokenRefreshCookieEvents.cs`
- Delete: `src/EasyGoogleAuth.Web/Services/GoogleTokenRefreshService.cs`
- Delete: `src/EasyGoogleAuth.Web/Services/GoogleTokenRefreshResult.cs`
- Delete: `tests/EasyGoogleAuth.Web.Tests/Services/GoogleTokenRefreshServiceTests.cs`
- Modify: `src/EasyGoogleAuth.Web/Program.cs`

**Interfaces:**
- Consumes: `AppAccessTokenIssuer.Issue(DateTimeOffset now)`（Task 1）、`TokenExpiryEvaluator.ShouldRefresh(...)`（既有）
- Produces: 註冊為 `CookieAuthenticationOptions.EventsType` 的 `AppTokenCookieEvents`，登入當下核發、過期時靜默重刷 `app_access_token` / `app_access_token_expires_at`

- [ ] **Step 1: 建立 AppTokenCookieEvents**

Create `src/EasyGoogleAuth.Web/Services/AppTokenCookieEvents.cs`：

```csharp
using System.Globalization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace EasyGoogleAuth.Web.Services;

public sealed class AppTokenCookieEvents : CookieAuthenticationEvents
{
    private readonly ILogger<AppTokenCookieEvents> _logger;

    public AppTokenCookieEvents(ILogger<AppTokenCookieEvents> logger)
    {
        _logger = logger;
    }

    public override Task SigningIn(CookieSigningInContext context)
    {
        var (token, expiresAt) = AppAccessTokenIssuer.Issue(DateTimeOffset.UtcNow);

        context.Properties.StoreTokens(new[]
        {
            new AuthenticationToken { Name = "app_access_token", Value = token },
            new AuthenticationToken
            {
                Name = "app_access_token_expires_at",
                Value = expiresAt.ToString("o", CultureInfo.InvariantCulture)
            }
        });

        _logger.LogInformation("Issued app access token, expires at {ExpiresAt}", expiresAt);

        return Task.CompletedTask;
    }

    public override Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        var expiresAtValue = context.Properties.GetTokenValue("app_access_token_expires_at");

        if (expiresAtValue is null ||
            !DateTimeOffset.TryParse(expiresAtValue, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var expiresAt))
        {
            return Task.CompletedTask;
        }

        if (!TokenExpiryEvaluator.ShouldRefresh(expiresAt, DateTimeOffset.UtcNow, TimeSpan.Zero))
        {
            return Task.CompletedTask;
        }

        var (token, newExpiresAt) = AppAccessTokenIssuer.Issue(DateTimeOffset.UtcNow);
        context.Properties.UpdateTokenValue("app_access_token", token);
        context.Properties.UpdateTokenValue(
            "app_access_token_expires_at",
            newExpiresAt.ToString("o", CultureInfo.InvariantCulture));

        context.ShouldRenew = true;

        _logger.LogInformation("Refreshed app access token, new expiry {ExpiresAt}", newExpiresAt);

        return Task.CompletedTask;
    }
}
```

> **注意：** `SigningIn` 用 `StoreTokens` 而不是 `UpdateTokenValue`——因為此時 Cookie 的 Token 清單是空的，`UpdateTokenValue` 只能更新「已存在」的鍵，對不存在的鍵呼叫會靜默失敗、什麼都不會發生。`StoreTokens` 才能真正把這兩個鍵寫入清單。`ValidatePrincipal` 因為鍵已經在 `SigningIn` 時建立過，才能用 `UpdateTokenValue` 正常更新。

- [ ] **Step 2: 刪除舊的 Google Token 重刷相關檔案**

```bash
rm src/EasyGoogleAuth.Web/Services/TokenRefreshCookieEvents.cs
rm src/EasyGoogleAuth.Web/Services/GoogleTokenRefreshService.cs
rm src/EasyGoogleAuth.Web/Services/GoogleTokenRefreshResult.cs
rm tests/EasyGoogleAuth.Web.Tests/Services/GoogleTokenRefreshServiceTests.cs
```

- [ ] **Step 3: 修改 Program.cs**

Replace `src/EasyGoogleAuth.Web/Program.cs` 全部內容為：

```csharp
using EasyGoogleAuth.Web.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.Google;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
builder.Services.AddScoped<AppTokenCookieEvents>();

builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.EventsType = typeof(AppTokenCookieEvents);
        options.ExpireTimeSpan = TimeSpan.FromDays(1);
        options.SlidingExpiration = true;
    })
    .AddGoogle(options =>
    {
        options.ClientId = builder.Configuration["Google:ClientId"] ?? string.Empty;
        options.ClientSecret = builder.Configuration["Google:ClientSecret"] ?? string.Empty;
        options.Scope.Add("profile");
        options.Scope.Add("email");
    });

builder.Services.AddAuthorization();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
```

- [ ] **Step 4: 執行完整建置與測試確認成功**

Run: `dotnet build`
Expected: `Build succeeded.`，0 個警告、0 個錯誤

Run: `dotnet test`
Expected: 10 個測試全部 `Passed!`（`AppAccessTokenIssuerTests` 3 個 + `TokenExpiryEvaluatorTests` 7 個，`GoogleTokenRefreshServiceTests` 已刪除）

- [ ] **Step 5: Commit**

```bash
git add -A src/EasyGoogleAuth.Web/Services src/EasyGoogleAuth.Web/Program.cs tests/EasyGoogleAuth.Web.Tests/Services
git commit -m "feat: 新增 AppTokenCookieEvents 取代 Google Token 重刷，Cookie 改為 1 天階滑 Refresh 邊界"
```

---

## Task 5: 端對端手動驗證與文件收尾

**Files:**
- Modify: `README.md`

**Interfaces:**
- Consumes: 無
- Produces: 更新後的說明文件，反映自有 Token 機制

- [ ] **Step 1: 確認完整建置與測試通過**

Run: `dotnet build`
Expected: `Build succeeded.`

Run: `dotnet test`
Expected: 10 個測試全部 `Passed!`

- [ ] **Step 2: 手動驗證未登入導向**

Run: `dotnet run --project src/EasyGoogleAuth.Web`，瀏覽器造訪首頁網址（依 `src/EasyGoogleAuth.Web/Properties/launchSettings.json` 的 `applicationUrl`）。
Expected: 未登入 → 自動導向 `/Account/Login`

- [ ] **Step 3: 手動驗證完整登入與自有 Token 生命週期（需已設定真實 Google OAuth 憑證，見 README）**

1. 點擊「使用 Google 登入」完成 Google 帳號授權
   Expected: 導回首頁，顯示姓名、Email、頭像，以及「Access Token 到期時間」約為目前時間 + 15 分鐘
2. 點擊「手動重刷 Token」
   Expected: 頁面重新載入，到期時間更新為新的「現在 + 15 分鐘」
3. 用瀏覽器開發者工具清除本網站的 Cookie，重新整理首頁
   Expected: 被導向 `/Account/Login`，需要重新走一次完整的 Google 登入流程（此為驗證「Refresh Token 邊界」——Cookie 不存在時必須重新登入）

- [ ] **Step 4: 更新 README 說明**

Replace `README.md` 全部內容為：

```markdown
# GHLearning-EasyGoogleAuth

Gordon Hung Learning Easy Google Auth

ASP.NET Core (.NET 10) MVC 專案，示範 Google OAuth 第三方登入。
Google 僅用於一次性取得使用者身份（email/name/picture），
登入之後由應用程式自己核發並管理 Access Token（15 分鐘，過期自動靜默重刷）
與 Refresh Token（Cookie 本身，1 天，使用者有活動即階滑延長；
Cookie 過期或不存在時需重新走一次完整的 Google 登入流程）。

設計文件：
- `docs/superpowers/specs/2026-07-11-google-auth-design.md`（原始 Google Token 直接重刷設計）
- `docs/superpowers/specs/2026-07-11-app-owned-token-design.md`（改為自有 Token 機制的設計）

實作計畫：
- `docs/superpowers/plans/2026-07-11-google-auth-login.md`
- `docs/superpowers/plans/2026-07-11-app-owned-token-migration.md`

## 建立 Google OAuth 用戶端

1. 前往 [Google Cloud Console](https://console.cloud.google.com/) 建立專案（若尚未建立）
2. 進入「API 和服務」→「憑證」→「建立憑證」→「OAuth 用戶端 ID」
3. 應用程式類型選擇「網頁應用程式」
4. 在「已授權的重新導向 URI」加入：`{你實際執行的網址}/signin-google`
   （實際網址請看 `src/EasyGoogleAuth.Web/Properties/launchSettings.json` 的 `applicationUrl`，
   例如 `https://localhost:7252/signin-google`。此檔案不進版控，每台機器 / 每次重新 scaffold 產生的埠號可能不同，
   **必須和瀏覽器實際造訪的網址逐字元一致**，否則會出現 `redirect_uri_mismatch` 錯誤）
5. 建立完成後取得 `Client ID` 與 `Client Secret`

## 設定機密資訊（User Secrets）

於 `src/EasyGoogleAuth.Web` 目錄下執行：

```bash
dotnet user-secrets init
dotnet user-secrets set "Google:ClientId" "<你的 Client ID>"
dotnet user-secrets set "Google:ClientSecret" "<你的 Client Secret>"
```

若尚未設定，`appsettings.json` 內建的佔位字串會讓專案仍可正常啟動與瀏覽，
只有實際觸發 Google 登入時才會因為用戶端不存在而失敗。

## 執行專案

```bash
dotnet run --project src/EasyGoogleAuth.Web
```

瀏覽器造訪主控台顯示的網址，會自動導向登入頁。

## 執行測試

```bash
dotnet test
```
```

- [ ] **Step 5: Commit**

```bash
git add README.md
git commit -m "docs: 更新 README 反映自有 Access/Refresh Token 機制"
```
