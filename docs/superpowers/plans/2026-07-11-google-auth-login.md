# Google 第三方登入（自有 Token + 自動/手動重刷）Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 建立一個 ASP.NET Core (.NET 10) MVC 應用程式，支援 Google OAuth 登入（僅用於一次性取得身份），登入後由應用程式自己核發並管理 Access Token（過期自動靜默重刷）與 Refresh Token（Cookie 本身，階滑延長），同時提供手動重刷按鈕供學習觀察。

**Architecture:** 使用 `Microsoft.AspNetCore.Authentication.Cookies` 作為主要登入態，同時作為「Refresh Token」邊界；`Microsoft.AspNetCore.Authentication.Google` 只用來取得使用者身份。自訂 `AppTokenCookieEvents`（覆寫 `CookieAuthenticationEvents.SigningIn` / `ValidatePrincipal`）在登入當下核發、每次請求檢查並靜默重刷應用程式自己的 Access Token（`AppAccessTokenIssuer`，純本地邏輯，不呼叫任何外部服務）。

**Tech Stack:** .NET 10 SDK、ASP.NET Core MVC、Microsoft.AspNetCore.Authentication.Google、xUnit（測試）

## Global Constraints

- 目標框架：`net10.0`
- 專案型態：ASP.NET Core **MVC**（Controller + View），不使用 Razor Pages
- Google OAuth scope 僅限身份識別：`openid`（預設）、`profile`、`email`，不需要 `access_type=offline`、`prompt=consent`，Google 的 access_token/refresh_token 不保存、不使用
- Access Token 效期：`AppAccessTokenIssuer.AccessTokenLifetime`（設計建議 15 分鐘；目前程式碼為方便手動測試暫調為 1 分鐘）
- Refresh Token 邊界：Cookie `ExpireTimeSpan`（設計建議 1 天、`SlidingExpiration=true`；目前程式碼暫調為 5 分鐘方便測試）
- Access Token 核發/重刷完全是本地邏輯，不呼叫任何外部服務，不會失敗，因此不需要登出/失敗分支
- `appsettings.json` 的 `Google:ClientId`/`Google:ClientSecret` **必須是非空字串佔位**（不可留空字串），因為 `OAuthOptions.Validate()` 會在每個請求進入驗證中介軟體時觸發，空字串會讓整站任何路徑都回傳 500；真實機密一律透過 `dotnet user-secrets` 管理，不得寫入會被提交到 git 的檔案
- 不使用資料庫或分散式快取，Token 僅存於驗證 Cookie 的 `AuthenticationProperties`

---

## Task 1: 建立方案與 Web 專案骨架

**Files:**
- Create: `GHLearning.GoogleAuthSample.slnx`
- Create: `src/GHLearning.GoogleAuthSample.Web/GHLearning.GoogleAuthSample.Web.csproj`（及 `dotnet new mvc` 產生的預設檔案）

**Interfaces:**
- Consumes: 無（起始任務）
- Produces: 可建置、可執行的空白 MVC 專案，供後續任務加入功能

- [ ] **Step 1: 確認 .NET 10 SDK 已安裝**

Run: `dotnet --list-sdks`
Expected: 輸出包含 `10.0.x` 開頭的版本

- [ ] **Step 2: 建立方案檔**

Run（於 repo 根目錄）：
```bash
dotnet new sln -n GHLearning.GoogleAuthSample
```

Expected: 產生 `GHLearning.GoogleAuthSample.slnx`（.NET 10 SDK 預設使用新版 `.slnx` 方案檔格式，而非傳統 `.sln`，後續 `dotnet sln` 指令一律指向這個檔名）

- [ ] **Step 3: 建立 MVC 專案**

Run:
```bash
dotnet new mvc -n GHLearning.GoogleAuthSample.Web -o src/GHLearning.GoogleAuthSample.Web --framework net10.0
```

- [ ] **Step 4: 加入方案**

Run:
```bash
dotnet sln GHLearning.GoogleAuthSample.slnx add src/GHLearning.GoogleAuthSample.Web/GHLearning.GoogleAuthSample.Web.csproj
```

- [ ] **Step 5: 驗證建置成功**

Run: `dotnet build`
Expected: `Build succeeded.`，無錯誤訊息

- [ ] **Step 6: Commit**

```bash
git add GHLearning.GoogleAuthSample.slnx src/GHLearning.GoogleAuthSample.Web
git commit -m "scaffold: 建立 GHLearning.GoogleAuthSample.Web MVC 專案骨架"
```

---

## Task 2: 建立測試專案

**Files:**
- Create: `tests/GHLearning.GoogleAuthSample.Web.Tests/GHLearning.GoogleAuthSample.Web.Tests.csproj`

**Interfaces:**
- Consumes: `src/GHLearning.GoogleAuthSample.Web/GHLearning.GoogleAuthSample.Web.csproj`（專案參照）
- Produces: 可執行 `dotnet test` 的測試專案，供後續任務加入實際測試

- [ ] **Step 1: 建立 xUnit 測試專案**

Run:
```bash
dotnet new xunit -n GHLearning.GoogleAuthSample.Web.Tests -o tests/GHLearning.GoogleAuthSample.Web.Tests --framework net10.0
```

- [ ] **Step 2: 加入專案參照與方案**

Run:
```bash
dotnet add tests/GHLearning.GoogleAuthSample.Web.Tests/GHLearning.GoogleAuthSample.Web.Tests.csproj reference src/GHLearning.GoogleAuthSample.Web/GHLearning.GoogleAuthSample.Web.csproj
dotnet sln GHLearning.GoogleAuthSample.slnx add tests/GHLearning.GoogleAuthSample.Web.Tests/GHLearning.GoogleAuthSample.Web.Tests.csproj
```

- [ ] **Step 3: 驗證測試可執行**

Run: `dotnet test`
Expected: 範本內建的 `Test1` 通過，輸出 `Passed!`

- [ ] **Step 4: 移除範本佔位測試檔**

刪除 `tests/GHLearning.GoogleAuthSample.Web.Tests/UnitTest1.cs`（範本產生的佔位測試，後續任務會加入真正的測試檔案）

- [ ] **Step 5: Commit**

```bash
git add tests/GHLearning.GoogleAuthSample.Web.Tests GHLearning.GoogleAuthSample.slnx
git commit -m "test: 建立 GHLearning.GoogleAuthSample.Web.Tests 測試專案骨架"
```

---

## Task 3: TokenExpiryEvaluator（Token 到期判斷純邏輯）

**Files:**
- Create: `src/GHLearning.GoogleAuthSample.Web/Services/TokenExpiryEvaluator.cs`
- Test: `tests/GHLearning.GoogleAuthSample.Web.Tests/Services/TokenExpiryEvaluatorTests.cs`

**Interfaces:**
- Consumes: 無
- Produces: `TokenExpiryEvaluator.ShouldRefresh(DateTimeOffset? expiresAt, DateTimeOffset now, TimeSpan threshold) -> bool`，供 Task 6 的 `AppTokenCookieEvents` 使用

- [ ] **Step 1: 寫失敗測試**

Create `tests/GHLearning.GoogleAuthSample.Web.Tests/Services/TokenExpiryEvaluatorTests.cs`：

```csharp
using System;
using GHLearning.GoogleAuthSample.Web.Services;
using Xunit;

namespace GHLearning.GoogleAuthSample.Web.Tests.Services;

public class TokenExpiryEvaluatorTests
{
    [Fact]
    public void ShouldRefresh_ReturnsFalse_WhenExpiresAtIsNull()
    {
        var result = TokenExpiryEvaluator.ShouldRefresh(null, DateTimeOffset.UtcNow, TimeSpan.FromMinutes(5));

        Assert.False(result);
    }

    [Fact]
    public void ShouldRefresh_ReturnsFalse_WhenRemainingTimeExceedsThreshold()
    {
        var now = DateTimeOffset.UtcNow;
        var expiresAt = now.AddMinutes(10);

        var result = TokenExpiryEvaluator.ShouldRefresh(expiresAt, now, TimeSpan.FromMinutes(5));

        Assert.False(result);
    }

    [Fact]
    public void ShouldRefresh_ReturnsTrue_WhenRemainingTimeIsLessThanThreshold()
    {
        var now = DateTimeOffset.UtcNow;
        var expiresAt = now.AddMinutes(3);

        var result = TokenExpiryEvaluator.ShouldRefresh(expiresAt, now, TimeSpan.FromMinutes(5));

        Assert.True(result);
    }

    [Fact]
    public void ShouldRefresh_ReturnsTrue_WhenAlreadyExpired()
    {
        var now = DateTimeOffset.UtcNow;
        var expiresAt = now.AddMinutes(-1);

        var result = TokenExpiryEvaluator.ShouldRefresh(expiresAt, now, TimeSpan.FromMinutes(5));

        Assert.True(result);
    }

    [Fact]
    public void ShouldRefresh_ReturnsFalse_WhenRemainingTimeExactlyEqualsThreshold()
    {
        var now = DateTimeOffset.UtcNow;
        var expiresAt = now.Add(TimeSpan.FromMinutes(5));

        var result = TokenExpiryEvaluator.ShouldRefresh(expiresAt, now, TimeSpan.FromMinutes(5));

        Assert.False(result);
    }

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
}
```

- [ ] **Step 2: 執行測試確認失敗**

Run: `dotnet test --filter TokenExpiryEvaluatorTests`
Expected: FAIL（編譯錯誤，因為 `TokenExpiryEvaluator` 尚未存在）

- [ ] **Step 3: 實作最小可行程式碼**

Create `src/GHLearning.GoogleAuthSample.Web/Services/TokenExpiryEvaluator.cs`：

```csharp
namespace GHLearning.GoogleAuthSample.Web.Services;

public static class TokenExpiryEvaluator
{
    public static bool ShouldRefresh(DateTimeOffset? expiresAt, DateTimeOffset now, TimeSpan threshold)
    {
        if (expiresAt is null)
        {
            return false;
        }

        return expiresAt.Value - now < threshold;
    }
}
```

- [ ] **Step 4: 執行測試確認通過**

Run: `dotnet test --filter TokenExpiryEvaluatorTests`
Expected: 7 個測試全部 `Passed!`

- [ ] **Step 5: Commit**

```bash
git add src/GHLearning.GoogleAuthSample.Web/Services/TokenExpiryEvaluator.cs tests/GHLearning.GoogleAuthSample.Web.Tests/Services/TokenExpiryEvaluatorTests.cs
git commit -m "feat: 新增 TokenExpiryEvaluator 判斷 Token 是否需要重刷"
```

---

## Task 4: AppAccessTokenIssuer（自有 Access Token 核發邏輯）

**Files:**
- Create: `src/GHLearning.GoogleAuthSample.Web/Services/AppAccessTokenIssuer.cs`
- Test: `tests/GHLearning.GoogleAuthSample.Web.Tests/Services/AppAccessTokenIssuerTests.cs`

**Interfaces:**
- Consumes: 無
- Produces: `AppAccessTokenIssuer.Issue(DateTimeOffset now) -> (string Token, DateTimeOffset ExpiresAt)`、`AppAccessTokenIssuer.AccessTokenLifetime`（`TimeSpan`），供 Task 6 的 `AppTokenCookieEvents` 與 Task 8 的 `HomeController` 使用

- [ ] **Step 1: 寫失敗測試**

Create `tests/GHLearning.GoogleAuthSample.Web.Tests/Services/AppAccessTokenIssuerTests.cs`：

```csharp
using System;
using GHLearning.GoogleAuthSample.Web.Services;
using Xunit;

namespace GHLearning.GoogleAuthSample.Web.Tests.Services;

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
    public void Issue_ReturnsExpiresAtOneAccessTokenLifetimeAfterNow()
    {
        var now = DateTimeOffset.UtcNow;

        var (_, expiresAt) = AppAccessTokenIssuer.Issue(now);

        Assert.Equal(now.Add(AppAccessTokenIssuer.AccessTokenLifetime), expiresAt);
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

Create `src/GHLearning.GoogleAuthSample.Web/Services/AppAccessTokenIssuer.cs`：

```csharp
namespace GHLearning.GoogleAuthSample.Web.Services;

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

> 設計建議值為 15 分鐘；若要方便手動測試觀察自動重刷行為，可暫時改小（例如 `TimeSpan.FromMinutes(1)`），測試完再改回來。

- [ ] **Step 4: 執行測試確認通過**

Run: `dotnet test --filter AppAccessTokenIssuerTests`
Expected: 3 個測試全部 `Passed!`

- [ ] **Step 5: Commit**

```bash
git add src/GHLearning.GoogleAuthSample.Web/Services/AppAccessTokenIssuer.cs tests/GHLearning.GoogleAuthSample.Web.Tests/Services/AppAccessTokenIssuerTests.cs
git commit -m "feat: 新增 AppAccessTokenIssuer 核發應用程式自有 Access Token"
```

---

## Task 5: 設定 Cookie + Google 驗證（Program.cs / appsettings）

**Files:**
- Modify: `src/GHLearning.GoogleAuthSample.Web/GHLearning.GoogleAuthSample.Web.csproj`（加入 `Microsoft.AspNetCore.Authentication.Google` 套件）
- Modify: `src/GHLearning.GoogleAuthSample.Web/Program.cs`
- Modify: `src/GHLearning.GoogleAuthSample.Web/appsettings.json`

**Interfaces:**
- Consumes: 無
- Produces: 已註冊的 `CookieAuthenticationDefaults.AuthenticationScheme` 與 `GoogleDefaults.AuthenticationScheme`，供 Task 7 的 `AccountController` 呼叫 `Challenge(...)` 使用；`IConfiguration["Google:ClientId"]` / `["Google:ClientSecret"]` 設定鍵供 `GoogleOptions` 使用

- [ ] **Step 1: 加入 Google 驗證套件**

Run:
```bash
dotnet add src/GHLearning.GoogleAuthSample.Web/GHLearning.GoogleAuthSample.Web.csproj package Microsoft.AspNetCore.Authentication.Google
```

- [ ] **Step 2: 在 appsettings.json 加入設定鍵（不含真實機密，但不可為空字串）**

Modify `src/GHLearning.GoogleAuthSample.Web/appsettings.json`，在最外層物件加入：

```json
{
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft.AspNetCore": "Warning"
    }
  },
  "Google": {
    "ClientId": "REPLACE_WITH_GOOGLE_CLIENT_ID",
    "ClientSecret": "REPLACE_WITH_GOOGLE_CLIENT_SECRET"
  },
  "AllowedHosts": "*"
}
```

> **注意：** `AddGoogle()` 底層的 `OAuthOptions.Validate()` 會在**每一個請求**進入 `AuthenticationMiddleware` 時被觸發（不只是觸發 Google 登入時），若 `ClientId`/`ClientSecret` 為空字串會拋出 `ArgumentException`，導致整個網站任何路徑都回傳 500。因此這裡必須放非空白的佔位字串，而不能留空字串，才能讓專案在未設定真實憑證前仍可正常啟動與瀏覽。

- [ ] **Step 3: 用 User Secrets 設定真實 Google OAuth 憑證（手動步驟，需先在 Google Cloud Console 建立 OAuth 用戶端）**

Run（於 `src/GHLearning.GoogleAuthSample.Web` 目錄下）：
```bash
dotnet user-secrets init
dotnet user-secrets set "Google:ClientId" "<Google Cloud Console 取得的 Client ID>"
dotnet user-secrets set "Google:ClientSecret" "<Google Cloud Console 取得的 Client Secret>"
```

若尚未申請憑證，可先跳過此步驟——專案仍可建置與啟動，只有實際觸發 Google 登入時才需要真實憑證。

- [ ] **Step 4: 覆寫 Program.cs，加入 Cookie + Google 驗證設定**

Replace `src/GHLearning.GoogleAuthSample.Web/Program.cs` 全部內容為：

```csharp
using GHLearning.GoogleAuthSample.Web.Services;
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

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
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

（`AppTokenCookieEvents` 會在 Task 6 建立，此時先不建立，Program.cs 先寫好完整內容，Task 6 建立好類別後即可直接建置成功。）

- [ ] **Step 5: 驗證建置與啟動成功**

Run: `dotnet build`
Expected: `Build succeeded.`（因為 `AppTokenCookieEvents` 尚未建立，此步驟預期會編譯失敗，屬於過渡狀態；建議把 Task 5 與 Task 6 視為同一次提交前的連續步驟，Task 6 完成後再一起驗證與 Commit）

- [ ] **Step 6: Commit**

```bash
git add src/GHLearning.GoogleAuthSample.Web/GHLearning.GoogleAuthSample.Web.csproj src/GHLearning.GoogleAuthSample.Web/Program.cs src/GHLearning.GoogleAuthSample.Web/appsettings.json
git commit -m "feat: 設定 Cookie + Google OAuth 驗證（Cookie 1天階滑作為 Refresh Token 邊界）"
```

---

## Task 6: AppTokenCookieEvents（自有 Token 核發與自動重刷）

**Files:**
- Create: `src/GHLearning.GoogleAuthSample.Web/Services/AppTokenCookieEvents.cs`

**Interfaces:**
- Consumes: `AppAccessTokenIssuer.Issue(DateTimeOffset now)`（Task 4）、`TokenExpiryEvaluator.ShouldRefresh(...)`（Task 3）
- Produces: 註冊為 `CookieAuthenticationOptions.EventsType` 的 `AppTokenCookieEvents` 類別（已在 Task 5 的 Program.cs 中註冊 `options.EventsType = typeof(AppTokenCookieEvents)` 與 `builder.Services.AddScoped<AppTokenCookieEvents>()`），於登入當下核發、每次請求驗證時自動重刷即將過期的 Access Token

> 此類別會操作 `CookieSigningInContext` / `CookieValidatePrincipalContext`，但實作本身不呼叫任何需要 `HttpContext.RequestServices` 解析服務的擴充方法（例如 `SignOutAsync`），因此可以手動建構這兩個 context 物件搭配 `NullLogger<AppTokenCookieEvents>.Instance` 直接單元測試，不需要完整的驗證管線、TestServer 或 mock 框架。

- [ ] **Step 1: 實作 AppTokenCookieEvents**

Create `src/GHLearning.GoogleAuthSample.Web/Services/AppTokenCookieEvents.cs`：

```csharp
using System.Globalization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace GHLearning.GoogleAuthSample.Web.Services;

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

- [ ] **Step 2: 撰寫測試**

Create `tests/GHLearning.GoogleAuthSample.Web.Tests/Services/AppTokenCookieEventsTests.cs`：

```csharp
using System;
using System.Globalization;
using System.Security.Claims;
using GHLearning.GoogleAuthSample.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace GHLearning.GoogleAuthSample.Web.Tests.Services;

public class AppTokenCookieEventsTests
{
    private static readonly AuthenticationScheme Scheme =
        new(CookieAuthenticationDefaults.AuthenticationScheme, null, typeof(CookieAuthenticationHandler));

    private static AppTokenCookieEvents CreateEvents() =>
        new(NullLogger<AppTokenCookieEvents>.Instance);

    [Fact]
    public async Task SigningIn_StoresAppAccessTokenAndExpiresAtInProperties()
    {
        var events = CreateEvents();
        var properties = new AuthenticationProperties();
        var context = new CookieSigningInContext(
            new DefaultHttpContext(),
            Scheme,
            new CookieAuthenticationOptions(),
            new ClaimsPrincipal(new ClaimsIdentity()),
            properties,
            new CookieOptions());

        await events.SigningIn(context);

        var token = properties.GetTokenValue("app_access_token");
        var expiresAtValue = properties.GetTokenValue("app_access_token_expires_at");

        Assert.False(string.IsNullOrWhiteSpace(token));
        Assert.NotNull(expiresAtValue);
        Assert.True(DateTimeOffset.TryParse(expiresAtValue, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _));
    }

    private static CookieValidatePrincipalContext CreateValidatePrincipalContext(AuthenticationProperties properties)
    {
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity()), properties, Scheme.Name);

        return new CookieValidatePrincipalContext(
            new DefaultHttpContext(),
            Scheme,
            new CookieAuthenticationOptions(),
            ticket);
    }

    [Fact]
    public async Task ValidatePrincipal_DoesNotRenew_WhenAccessTokenNotYetExpired()
    {
        var events = CreateEvents();
        var properties = new AuthenticationProperties();
        var originalExpiresAt = DateTimeOffset.UtcNow.AddMinutes(10);
        properties.StoreTokens(new[]
        {
            new AuthenticationToken { Name = "app_access_token", Value = "original-token" },
            new AuthenticationToken
            {
                Name = "app_access_token_expires_at",
                Value = originalExpiresAt.ToString("o", CultureInfo.InvariantCulture)
            }
        });
        var context = CreateValidatePrincipalContext(properties);

        await events.ValidatePrincipal(context);

        Assert.False(context.ShouldRenew);
        Assert.Equal("original-token", properties.GetTokenValue("app_access_token"));
    }

    [Fact]
    public async Task ValidatePrincipal_RenewsToken_WhenAccessTokenAlreadyExpired()
    {
        var events = CreateEvents();
        var properties = new AuthenticationProperties();
        var expiredAt = DateTimeOffset.UtcNow.AddMinutes(-1);
        properties.StoreTokens(new[]
        {
            new AuthenticationToken { Name = "app_access_token", Value = "original-token" },
            new AuthenticationToken
            {
                Name = "app_access_token_expires_at",
                Value = expiredAt.ToString("o", CultureInfo.InvariantCulture)
            }
        });
        var context = CreateValidatePrincipalContext(properties);

        await events.ValidatePrincipal(context);

        Assert.True(context.ShouldRenew);
        var newToken = properties.GetTokenValue("app_access_token");
        var newExpiresAtValue = properties.GetTokenValue("app_access_token_expires_at");
        Assert.NotEqual("original-token", newToken);
        Assert.True(DateTimeOffset.TryParse(newExpiresAtValue, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var newExpiresAt));
        Assert.True(newExpiresAt > expiredAt);
    }

    [Fact]
    public async Task ValidatePrincipal_DoesNotRenew_WhenNoAccessTokenExpiryPresent()
    {
        var events = CreateEvents();
        var properties = new AuthenticationProperties();
        var context = CreateValidatePrincipalContext(properties);

        await events.ValidatePrincipal(context);

        Assert.False(context.ShouldRenew);
    }
}
```

> **注意（實測發現）：** .NET 10 的 `CookieSigningInContext` 建構子比舊版多了一個 `CookieOptions` 參數（`new CookieSigningInContext(httpContext, scheme, options, principal, properties, cookieOptions)`），若沿用舊版簽章會編譯失敗。

- [ ] **Step 3: 執行測試確認通過**

Run: `dotnet test --filter AppTokenCookieEventsTests`
Expected: 4 個測試全部 `Passed!`

- [ ] **Step 4: 驗證整體建置成功**

Run: `dotnet build`
Expected: `Build succeeded.`

Run: `dotnet test`
Expected: 14 個測試全部 `Passed!`（Task 3 的 7 個 + Task 4 的 3 個 + 本任務的 4 個）

- [ ] **Step 5: Commit**

```bash
git add src/GHLearning.GoogleAuthSample.Web/Services/AppTokenCookieEvents.cs tests/GHLearning.GoogleAuthSample.Web.Tests/Services/AppTokenCookieEventsTests.cs
git commit -m "feat: 新增 AppTokenCookieEvents 於登入時核發、Cookie 驗證時自動重刷自有 Access Token"
```

---

## Task 7: AccountController + Login 畫面

**Files:**
- Create: `src/GHLearning.GoogleAuthSample.Web/Controllers/AccountController.cs`
- Create: `src/GHLearning.GoogleAuthSample.Web/Views/Account/Login.cshtml`

**Interfaces:**
- Consumes: `GoogleDefaults.AuthenticationScheme`、`CookieAuthenticationDefaults.AuthenticationScheme`（Task 5 已註冊）
- Produces: `GET /Account/Login`、`POST /Account/GoogleLogin`、`POST /Account/Logout` 三個路由，供 Task 8 的 `[Authorize]` 首頁在未登入時導向使用

- [ ] **Step 1: 實作 AccountController**

Create `src/GHLearning.GoogleAuthSample.Web/Controllers/AccountController.cs`：

```csharp
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Mvc;

namespace GHLearning.GoogleAuthSample.Web.Controllers;

public class AccountController : Controller
{
    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToAction("Index", "Home");
        }

        ViewData["ReturnUrl"] = returnUrl ?? Url.Action("Index", "Home");
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult GoogleLogin(string? returnUrl = null)
    {
        var properties = new AuthenticationProperties
        {
            RedirectUri = returnUrl ?? Url.Action("Index", "Home")
        };

        return Challenge(properties, GoogleDefaults.AuthenticationScheme);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction("Login");
    }
}
```

- [ ] **Step 2: 建立 Login 畫面**

Create `src/GHLearning.GoogleAuthSample.Web/Views/Account/Login.cshtml`：

```cshtml
@{
    ViewData["Title"] = "登入";
}

<div class="text-center">
    <h1 class="display-5">GHLearning.GoogleAuthSample 登入</h1>
    <p class="text-muted">使用 Google 帳號登入以繼續</p>
    <form asp-controller="Account" asp-action="GoogleLogin" method="post">
        <input type="hidden" name="returnUrl" value="@ViewData["ReturnUrl"]" />
        <button type="submit" class="btn btn-primary btn-lg">使用 Google 登入</button>
    </form>
</div>
```

- [ ] **Step 3: 驗證建置成功**

Run: `dotnet build`
Expected: `Build succeeded.`

- [ ] **Step 4: 手動驗證登入導向（需已完成 Task 5 Step 3 的 User Secrets 設定）**

Run: `dotnet run --project src/GHLearning.GoogleAuthSample.Web`，瀏覽器造訪應用程式的登入頁（實際網址見 `src/GHLearning.GoogleAuthSample.Web/Properties/launchSettings.json` 的 `applicationUrl`），點擊「使用 Google 登入」。
Expected: 導向 Google 帳號選擇/同意畫面，且授權網址的 `scope` 參數為 `openid profile email`。若尚未設定真實憑證，此步驟會顯示 Google 的用戶端設定錯誤，屬預期行為。

- [ ] **Step 5: Commit**

```bash
git add src/GHLearning.GoogleAuthSample.Web/Controllers/AccountController.cs src/GHLearning.GoogleAuthSample.Web/Views/Account/Login.cshtml
git commit -m "feat: 新增 AccountController 與 Login 畫面（Google 登入/登出）"
```

---

## Task 8: HomeController + 受保護首頁（使用者資訊、Access Token 到期倒數、手動重刷）

**Files:**
- Modify: `src/GHLearning.GoogleAuthSample.Web/Controllers/HomeController.cs`
- Modify: `src/GHLearning.GoogleAuthSample.Web/Views/Home/Index.cshtml`
- Modify: `src/GHLearning.GoogleAuthSample.Web/Views/Shared/_Layout.cshtml`
- Delete: `src/GHLearning.GoogleAuthSample.Web/Views/Home/Privacy.cshtml`
- Create: `src/GHLearning.GoogleAuthSample.Web/Models/HomeIndexViewModel.cs`

**Interfaces:**
- Consumes: `AppAccessTokenIssuer.Issue(DateTimeOffset now)`（Task 4）、`CookieAuthenticationDefaults.AuthenticationScheme`（Task 5）
- Produces: `[Authorize]` 保護的 `GET /`（`Home/Index`）與 `POST /Home/RefreshToken`，最終使用者可見畫面

- [ ] **Step 1: 建立 HomeIndexViewModel**

Create `src/GHLearning.GoogleAuthSample.Web/Models/HomeIndexViewModel.cs`：

```csharp
using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;

namespace GHLearning.GoogleAuthSample.Web.Models;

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

- [ ] **Step 2: 覆寫 HomeController**

Replace `src/GHLearning.GoogleAuthSample.Web/Controllers/HomeController.cs` 全部內容為：

```csharp
using System.Diagnostics;
using GHLearning.GoogleAuthSample.Web.Models;
using GHLearning.GoogleAuthSample.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GHLearning.GoogleAuthSample.Web.Controllers;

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
                expiresAt.ToString("o", System.Globalization.CultureInfo.InvariantCulture));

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

`Error` action 對應 `app.UseExceptionHandler("/Home/Error")`（Task 5 已設定），保留範本產生的 `Views/Shared/Error.cshtml` 與 `Models/ErrorViewModel.cs` 不變，僅在此重新掛上對應的 action。

- [ ] **Step 3: 覆寫 Home/Index 畫面**

Replace `src/GHLearning.GoogleAuthSample.Web/Views/Home/Index.cshtml` 全部內容為：

```cshtml
@model GHLearning.GoogleAuthSample.Web.Models.HomeIndexViewModel
@{
    ViewData["Title"] = "首頁";
}

<div>
    <h1>歡迎，@Model.Name</h1>

    @if (!string.IsNullOrEmpty(Model.PictureUrl))
    {
        <img src="@Model.PictureUrl" alt="頭像" width="64" height="64" class="rounded-circle mb-3" />
    }

    <p>Email：@Model.Email</p>
    <p id="expiresAt" data-expires-at="@Model.ExpiresAt?.ToString("o")">
        Access Token 到期時間：@(Model.ExpiresAt?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") ?? "未知")
    </p>
    <p id="countdown" class="fw-bold"></p>

    <form asp-controller="Home" asp-action="RefreshToken" method="post" class="d-inline">
        <button type="submit" class="btn btn-secondary">手動重刷 Token</button>
    </form>

    <form asp-controller="Account" asp-action="Logout" method="post" class="d-inline">
        <button type="submit" class="btn btn-outline-danger">登出</button>
    </form>
</div>

@section Scripts {
    <script>
        const expiresAtEl = document.getElementById('expiresAt');
        const expiresAtRaw = expiresAtEl.dataset.expiresAt;

        if (expiresAtRaw) {
            const expiresAt = new Date(expiresAtRaw);
            const countdownEl = document.getElementById('countdown');

            setInterval(() => {
                const diffMs = expiresAt - new Date();

                if (diffMs <= 0) {
                    countdownEl.textContent = 'Token 已過期';
                    return;
                }

                const totalSeconds = Math.floor(diffMs / 1000);
                const minutes = Math.floor(totalSeconds / 60);
                const seconds = totalSeconds % 60;
                countdownEl.textContent = `剩餘時間：${minutes} 分 ${seconds} 秒`;
            }, 1000);
        }
    </script>
}
```

- [ ] **Step 4: 簡化 _Layout.cshtml**

Replace `src/GHLearning.GoogleAuthSample.Web/Views/Shared/_Layout.cshtml` 全部內容為：

```cshtml
<!DOCTYPE html>
<html lang="zh-Hant">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1.0" />
    <title>@ViewData["Title"] - GHLearning.GoogleAuthSample</title>
    <link rel="stylesheet" href="~/lib/bootstrap/dist/css/bootstrap.min.css" />
</head>
<body>
    <div class="container mt-4">
        @RenderBody()
    </div>
    @await RenderSectionAsync("Scripts", required: false)
</body>
</html>
```

- [ ] **Step 5: 刪除不再使用的 Privacy 畫面**

刪除檔案 `src/GHLearning.GoogleAuthSample.Web/Views/Home/Privacy.cshtml`（範本產生的頁面，本專案不使用；`HomeController` 已在 Step 2 被整個取代，不再包含 `Privacy` action）。

- [ ] **Step 6: 撰寫 HomeIndexViewModel 測試**

`HomeIndexViewModel.FromAuthenticateResult` 是靜態方法，可以手動建構 `AuthenticationTicket`/`AuthenticateResult` 直接測試，不需要完整 HttpContext 或 DI 容器。

Create `tests/GHLearning.GoogleAuthSample.Web.Tests/Models/HomeIndexViewModelTests.cs`：

```csharp
using System;
using System.Globalization;
using System.Security.Claims;
using GHLearning.GoogleAuthSample.Web.Models;
using Microsoft.AspNetCore.Authentication;
using Xunit;

namespace GHLearning.GoogleAuthSample.Web.Tests.Models;

public class HomeIndexViewModelTests
{
    private static AuthenticateResult BuildSuccessResult(
        string? name,
        string? email,
        string? picture,
        string? accessTokenExpiresAtValue)
    {
        var identity = new ClaimsIdentity("TestAuthType");

        if (name is not null)
        {
            identity.AddClaim(new Claim(ClaimTypes.Name, name));
        }

        if (email is not null)
        {
            identity.AddClaim(new Claim(ClaimTypes.Email, email));
        }

        if (picture is not null)
        {
            identity.AddClaim(new Claim("urn:google:picture", picture));
        }

        var principal = new ClaimsPrincipal(identity);

        var properties = new AuthenticationProperties();
        if (accessTokenExpiresAtValue is not null)
        {
            properties.StoreTokens(new[]
            {
                new AuthenticationToken { Name = "app_access_token", Value = "some-token" },
                new AuthenticationToken { Name = "app_access_token_expires_at", Value = accessTokenExpiresAtValue }
            });
        }

        var ticket = new AuthenticationTicket(principal, properties, "Cookies");
        return AuthenticateResult.Success(ticket);
    }

    [Fact]
    public void FromAuthenticateResult_ExtractsNameEmailAndPictureFromClaims()
    {
        var result = BuildSuccessResult("Gordon Hung", "gordon@example.com", "https://example.com/photo.jpg", null);

        var model = HomeIndexViewModel.FromAuthenticateResult(result);

        Assert.Equal("Gordon Hung", model.Name);
        Assert.Equal("gordon@example.com", model.Email);
        Assert.Equal("https://example.com/photo.jpg", model.PictureUrl);
    }

    [Fact]
    public void FromAuthenticateResult_ParsesExpiresAtFromAppAccessTokenExpiresAtToken()
    {
        var expiresAt = new DateTimeOffset(2026, 7, 11, 12, 0, 0, TimeSpan.Zero);
        var result = BuildSuccessResult("Gordon Hung", "gordon@example.com", null, expiresAt.ToString("o", CultureInfo.InvariantCulture));

        var model = HomeIndexViewModel.FromAuthenticateResult(result);

        Assert.Equal(expiresAt, model.ExpiresAt);
    }

    [Fact]
    public void FromAuthenticateResult_ReturnsNullExpiresAt_WhenTokenIsMissing()
    {
        var result = BuildSuccessResult("Gordon Hung", "gordon@example.com", null, null);

        var model = HomeIndexViewModel.FromAuthenticateResult(result);

        Assert.Null(model.ExpiresAt);
    }

    [Fact]
    public void FromAuthenticateResult_ReturnsNullExpiresAt_WhenTokenValueIsNotParsable()
    {
        var result = BuildSuccessResult("Gordon Hung", "gordon@example.com", null, "not-a-date");

        var model = HomeIndexViewModel.FromAuthenticateResult(result);

        Assert.Null(model.ExpiresAt);
    }

    [Fact]
    public void FromAuthenticateResult_ReturnsAllNullFields_WhenAuthenticateResultHasNoPrincipal()
    {
        var result = AuthenticateResult.NoResult();

        var model = HomeIndexViewModel.FromAuthenticateResult(result);

        Assert.Null(model.Name);
        Assert.Null(model.Email);
        Assert.Null(model.PictureUrl);
        Assert.Null(model.ExpiresAt);
    }
}
```

- [ ] **Step 7: 驗證建置成功**

Run: `dotnet build`
Expected: `Build succeeded.`，0 個警告、0 個錯誤

Run: `dotnet test`
Expected: 19 個測試全部 `Passed!`（Task 3 的 7 個 + Task 4 的 3 個 + Task 6 的 4 個 + 本任務的 5 個）

- [ ] **Step 8: 端對端手動驗證完整登入 + 重刷流程（需已設定真實 Google OAuth 憑證）**

Run: `dotnet run --project src/GHLearning.GoogleAuthSample.Web`
1. 瀏覽器造訪應用程式首頁網址
   Expected: 未登入 → 自動導向 `/Account/Login`
2. 點擊「使用 Google 登入」，完成 Google 帳號授權
   Expected: 導回首頁，顯示姓名、Email、頭像與 Access Token 到期時間倒數
3. 點擊「手動重刷 Token」
   Expected: 頁面重新載入，Token 到期時間更新為新的到期時間（比原本晚）
4. 用瀏覽器開發者工具清除本網站 Cookie 後重新整理首頁
   Expected: 被導向 `/Account/Login`，需重新走一次完整的 Google 登入流程
5. 點擊「登出」
   Expected: 導回 `/Account/Login`，再次造訪首頁需重新登入

- [ ] **Step 9: Commit**

```bash
git add -A src/GHLearning.GoogleAuthSample.Web/Controllers/HomeController.cs src/GHLearning.GoogleAuthSample.Web/Views/Home src/GHLearning.GoogleAuthSample.Web/Views/Shared/_Layout.cshtml src/GHLearning.GoogleAuthSample.Web/Models/HomeIndexViewModel.cs tests/GHLearning.GoogleAuthSample.Web.Tests/Models/HomeIndexViewModelTests.cs
git commit -m "feat: 新增受保護首頁，顯示使用者資訊、Access Token 到期倒數與手動重刷按鈕"
```

---

## Task 9: README 補充 Google Cloud Console 設定與執行說明

**Files:**
- Modify: `README.md`

**Interfaces:**
- Consumes: 無
- Produces: 完整的設定/執行說明文件，供學習者或未來重新設定環境時參考

- [ ] **Step 1: 補充 README 內容**

Replace `README.md` 全部內容為：

```markdown
# GHLearning-EasyGoogleAuth

Gordon Hung Learning Easy Google Auth

ASP.NET Core (.NET 10) MVC 專案，示範 Google OAuth 第三方登入。
Google 僅用於一次性取得使用者身份（email/name/picture），
登入之後由應用程式自己核發並管理 Access Token（過期自動靜默重刷）
與 Refresh Token（Cookie 本身，使用者有活動即階滑延長；
Cookie 過期或不存在時需重新走一次完整的 Google 登入流程）。

設計文件：`docs/superpowers/specs/2026-07-11-google-auth-design.md`
實作計畫：`docs/superpowers/plans/2026-07-11-google-auth-login.md`

## 建立 Google OAuth 用戶端

1. 前往 [Google Cloud Console](https://console.cloud.google.com/) 建立專案（若尚未建立）
2. 進入「API 和服務」→「憑證」→「建立憑證」→「OAuth 用戶端 ID」
3. 應用程式類型選擇「網頁應用程式」
4. 在「已授權的重新導向 URI」加入：`{你實際執行的網址}/signin-google`
   （實際網址請看 `src/GHLearning.GoogleAuthSample.Web/Properties/launchSettings.json` 的 `applicationUrl`。
   此檔案不進版控，每台機器 / 每次重新 scaffold 產生的埠號可能不同，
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
```

- [ ] **Step 2: Commit**

```bash
git add README.md
git commit -m "docs: 補充 Google OAuth 設定與執行說明"
```
