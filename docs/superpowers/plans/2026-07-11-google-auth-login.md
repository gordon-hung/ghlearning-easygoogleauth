# Google 第三方登入（Token + 自動/手動重刷）Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 建立一個 ASP.NET Core (.NET 10) MVC 應用程式，支援 Google OAuth 登入、Access/Refresh Token 的伺服器端（Cookie）儲存，並在 Token 即將過期時自動重刷，同時提供手動重刷按鈕供學習觀察。

**Architecture:** 使用 `Microsoft.AspNetCore.Authentication.Cookies` 作為主要登入態，`Microsoft.AspNetCore.Authentication.Google` 處理 OAuth 交換。自訂 `TokenRefreshCookieEvents`（覆寫 `CookieAuthenticationEvents.ValidatePrincipal`）在每次請求時檢查 Token 到期時間，透過自寫的 `GoogleTokenRefreshService`（直接呼叫 Google Token Endpoint 的 HTTP 服務）換發新 Access Token。

**Tech Stack:** .NET 10 SDK、ASP.NET Core MVC、Microsoft.AspNetCore.Authentication.Google、xUnit（測試）

## Global Constraints

- 目標框架：`net10.0`
- 專案型態：ASP.NET Core **MVC**（Controller + View），不使用 Razor Pages
- Google OAuth scope 僅限身份識別：`openid`、`profile`、`email`，不呼叫其他 Google API
- `GoogleOptions.SaveTokens = true`、`AccessType = "offline"`，並在 `OnRedirectToAuthorizationEndpoint` 附加 `prompt=consent`，確保每次登入都拿到 `refresh_token`
- Token 重刷門檻：剩餘時間 **少於 5 分鐘**才觸發重刷（`expiresAt - now < threshold`，等於門檻值不算）
- 不使用資料庫或分散式快取，Token 僅存於驗證 Cookie 的 `AuthenticationProperties`
- `ClientId` / `ClientSecret` 一律透過 `dotnet user-secrets` 管理，不得寫入會被提交到 git 的檔案
- 已知限制（不處理）：多個平行請求可能各自觸發一次重刷，不做分散式鎖

---

## Task 1: 建立方案與 Web 專案骨架

**Files:**
- Create: `EasyGoogleAuth.sln`
- Create: `src/EasyGoogleAuth.Web/EasyGoogleAuth.Web.csproj`（及 `dotnet new mvc` 產生的預設檔案）

**Interfaces:**
- Consumes: 無（起始任務）
- Produces: 可建置、可執行的空白 MVC 專案，供後續任務加入功能

- [ ] **Step 1: 確認 .NET 10 SDK 已安裝**

Run: `dotnet --list-sdks`
Expected: 輸出包含 `10.0.x` 開頭的版本。若沒有，需先安裝 .NET 10 SDK 才能繼續。

- [ ] **Step 2: 建立方案檔**

Run（於 repo 根目錄 `C:\00.git\GHLearning-EasyGoogleAuth`）：
```bash
dotnet new sln -n EasyGoogleAuth
```

- [ ] **Step 3: 建立 MVC 專案**

Run:
```bash
dotnet new mvc -n EasyGoogleAuth.Web -o src/EasyGoogleAuth.Web --framework net10.0
```

- [ ] **Step 4: 加入方案**

Run:
```bash
dotnet sln EasyGoogleAuth.sln add src/EasyGoogleAuth.Web/EasyGoogleAuth.Web.csproj
```

- [ ] **Step 5: 驗證建置成功**

Run: `dotnet build`
Expected: `Build succeeded.`，無錯誤訊息

- [ ] **Step 6: Commit**

```bash
git add EasyGoogleAuth.sln src/EasyGoogleAuth.Web
git commit -m "scaffold: 建立 EasyGoogleAuth.Web MVC 專案骨架"
```

---

## Task 2: 建立測試專案

**Files:**
- Create: `tests/EasyGoogleAuth.Web.Tests/EasyGoogleAuth.Web.Tests.csproj`
- Create: `tests/EasyGoogleAuth.Web.Tests/UnitTest1.cs`（由範本產生，本任務結束前會被 Task 3 取代/擴充，先確認測試骨架可執行）

**Interfaces:**
- Consumes: `src/EasyGoogleAuth.Web/EasyGoogleAuth.Web.csproj`（專案參照）
- Produces: 可執行 `dotnet test` 的測試專案，供 Task 3、Task 4 加入實際測試

- [ ] **Step 1: 建立 xUnit 測試專案**

Run:
```bash
dotnet new xunit -n EasyGoogleAuth.Web.Tests -o tests/EasyGoogleAuth.Web.Tests --framework net10.0
```

- [ ] **Step 2: 加入專案參照與方案**

Run:
```bash
dotnet add tests/EasyGoogleAuth.Web.Tests/EasyGoogleAuth.Web.Tests.csproj reference src/EasyGoogleAuth.Web/EasyGoogleAuth.Web.csproj
dotnet sln EasyGoogleAuth.sln add tests/EasyGoogleAuth.Web.Tests/EasyGoogleAuth.Web.Tests.csproj
```

- [ ] **Step 3: 驗證測試可執行**

Run: `dotnet test`
Expected: 範本內建的 `Test1` 通過，輸出 `Passed!`

- [ ] **Step 4: 移除範本佔位測試檔**

刪除 `tests/EasyGoogleAuth.Web.Tests/UnitTest1.cs`（其內容僅為範本佔位測試，後續任務會加入真正的測試檔案）。

- [ ] **Step 5: Commit**

```bash
git add tests/EasyGoogleAuth.Web.Tests EasyGoogleAuth.sln
git commit -m "test: 建立 EasyGoogleAuth.Web.Tests 測試專案骨架"
```

---

## Task 3: TokenExpiryEvaluator（Token 到期判斷純邏輯）

**Files:**
- Create: `src/EasyGoogleAuth.Web/Services/TokenExpiryEvaluator.cs`
- Test: `tests/EasyGoogleAuth.Web.Tests/Services/TokenExpiryEvaluatorTests.cs`

**Interfaces:**
- Consumes: 無
- Produces: `TokenExpiryEvaluator.ShouldRefresh(DateTimeOffset? expiresAt, DateTimeOffset now, TimeSpan threshold) -> bool`，供 Task 6 的 `TokenRefreshCookieEvents` 使用

- [ ] **Step 1: 寫失敗測試**

Create `tests/EasyGoogleAuth.Web.Tests/Services/TokenExpiryEvaluatorTests.cs`：

```csharp
using System;
using EasyGoogleAuth.Web.Services;
using Xunit;

namespace EasyGoogleAuth.Web.Tests.Services;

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
}
```

- [ ] **Step 2: 執行測試確認失敗**

Run: `dotnet test --filter TokenExpiryEvaluatorTests`
Expected: FAIL（編譯錯誤，因為 `TokenExpiryEvaluator` 尚未存在）

- [ ] **Step 3: 實作最小可行程式碼**

Create `src/EasyGoogleAuth.Web/Services/TokenExpiryEvaluator.cs`：

```csharp
namespace EasyGoogleAuth.Web.Services;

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
Expected: 5 個測試全部 `Passed!`

- [ ] **Step 5: Commit**

```bash
git add src/EasyGoogleAuth.Web/Services/TokenExpiryEvaluator.cs tests/EasyGoogleAuth.Web.Tests/Services/TokenExpiryEvaluatorTests.cs
git commit -m "feat: 新增 TokenExpiryEvaluator 判斷 Token 是否需要重刷"
```

---

## Task 4: GoogleTokenRefreshService（呼叫 Google Token Endpoint）

**Files:**
- Create: `src/EasyGoogleAuth.Web/Services/GoogleTokenRefreshResult.cs`
- Create: `src/EasyGoogleAuth.Web/Services/GoogleTokenRefreshService.cs`
- Test: `tests/EasyGoogleAuth.Web.Tests/Services/GoogleTokenRefreshServiceTests.cs`

**Interfaces:**
- Consumes: `IConfiguration`（讀取 `Authentication:Google:ClientId` / `Authentication:Google:ClientSecret`）、`HttpClient`
- Produces:
  - `GoogleTokenRefreshResult`：`bool IsSuccess`、`string? AccessToken`、`int ExpiresInSeconds`、`string? Error`，靜態工廠 `Success(string accessToken, int expiresInSeconds)` / `Failure(string error)`
  - `GoogleTokenRefreshService.RefreshAsync(string refreshToken, CancellationToken cancellationToken = default) -> Task<GoogleTokenRefreshResult>`，供 Task 6 的 `TokenRefreshCookieEvents` 與 Task 8 的 `HomeController.RefreshToken` 使用

- [ ] **Step 1: 寫失敗測試**

Create `tests/EasyGoogleAuth.Web.Tests/Services/GoogleTokenRefreshServiceTests.cs`：

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using EasyGoogleAuth.Web.Services;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace EasyGoogleAuth.Web.Tests.Services;

public class GoogleTokenRefreshServiceTests
{
    private static IConfiguration BuildConfiguration()
    {
        var settings = new Dictionary<string, string?>
        {
            ["Authentication:Google:ClientId"] = "test-client-id",
            ["Authentication:Google:ClientSecret"] = "test-client-secret"
        };

        return new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
    }

    [Fact]
    public async Task RefreshAsync_ReturnsSuccessResult_WhenGoogleRespondsWithAccessToken()
    {
        var responseJson = JsonSerializer.Serialize(new { access_token = "new-access-token", expires_in = 3599 });
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK, responseJson);
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://oauth2.googleapis.com") };
        var service = new GoogleTokenRefreshService(httpClient, BuildConfiguration());

        var result = await service.RefreshAsync("fake-refresh-token");

        Assert.True(result.IsSuccess);
        Assert.Equal("new-access-token", result.AccessToken);
        Assert.Equal(3599, result.ExpiresInSeconds);
        Assert.Equal("refresh_token", handler.CapturedFormValues!["grant_type"]);
        Assert.Equal("fake-refresh-token", handler.CapturedFormValues["refresh_token"]);
        Assert.Equal("test-client-id", handler.CapturedFormValues["client_id"]);
        Assert.Equal("test-client-secret", handler.CapturedFormValues["client_secret"]);
    }

    [Fact]
    public async Task RefreshAsync_ReturnsFailureResult_WhenGoogleRespondsWithInvalidGrant()
    {
        var responseJson = JsonSerializer.Serialize(new { error = "invalid_grant", error_description = "Token has been revoked" });
        var handler = new FakeHttpMessageHandler(HttpStatusCode.BadRequest, responseJson);
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://oauth2.googleapis.com") };
        var service = new GoogleTokenRefreshService(httpClient, BuildConfiguration());

        var result = await service.RefreshAsync("revoked-refresh-token");

        Assert.False(result.IsSuccess);
        Assert.Contains("invalid_grant", result.Error);
    }

    private sealed class FakeHttpMessageHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _statusCode;
        private readonly string _responseBody;

        public IDictionary<string, string>? CapturedFormValues { get; private set; }

        public FakeHttpMessageHandler(HttpStatusCode statusCode, string responseBody)
        {
            _statusCode = statusCode;
            _responseBody = responseBody;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Content is not null)
            {
                var raw = await request.Content.ReadAsStringAsync(cancellationToken);
                CapturedFormValues = raw
                    .Split('&')
                    .Select(pair => pair.Split('='))
                    .ToDictionary(
                        parts => Uri.UnescapeDataString(parts[0]),
                        parts => Uri.UnescapeDataString(parts[1]));
            }

            return new HttpResponseMessage(_statusCode)
            {
                Content = new StringContent(_responseBody, Encoding.UTF8, "application/json")
            };
        }
    }
}
```

- [ ] **Step 2: 執行測試確認失敗**

Run: `dotnet test --filter GoogleTokenRefreshServiceTests`
Expected: FAIL（編譯錯誤，因為 `GoogleTokenRefreshService` 與 `GoogleTokenRefreshResult` 尚未存在）

- [ ] **Step 3: 實作 GoogleTokenRefreshResult**

Create `src/EasyGoogleAuth.Web/Services/GoogleTokenRefreshResult.cs`：

```csharp
namespace EasyGoogleAuth.Web.Services;

public sealed class GoogleTokenRefreshResult
{
    public bool IsSuccess { get; }
    public string? AccessToken { get; }
    public int ExpiresInSeconds { get; }
    public string? Error { get; }

    private GoogleTokenRefreshResult(bool isSuccess, string? accessToken, int expiresInSeconds, string? error)
    {
        IsSuccess = isSuccess;
        AccessToken = accessToken;
        ExpiresInSeconds = expiresInSeconds;
        Error = error;
    }

    public static GoogleTokenRefreshResult Success(string accessToken, int expiresInSeconds) =>
        new(true, accessToken, expiresInSeconds, null);

    public static GoogleTokenRefreshResult Failure(string error) =>
        new(false, null, 0, error);
}
```

- [ ] **Step 4: 實作 GoogleTokenRefreshService**

Create `src/EasyGoogleAuth.Web/Services/GoogleTokenRefreshService.cs`：

```csharp
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace EasyGoogleAuth.Web.Services;

public sealed class GoogleTokenRefreshService
{
    private const string TokenEndpoint = "https://oauth2.googleapis.com/token";

    private readonly HttpClient _httpClient;
    private readonly string _clientId;
    private readonly string _clientSecret;

    public GoogleTokenRefreshService(HttpClient httpClient, IConfiguration configuration)
    {
        _httpClient = httpClient;
        _clientId = configuration["Authentication:Google:ClientId"]
            ?? throw new InvalidOperationException("Authentication:Google:ClientId is not configured.");
        _clientSecret = configuration["Authentication:Google:ClientSecret"]
            ?? throw new InvalidOperationException("Authentication:Google:ClientSecret is not configured.");
    }

    public async Task<GoogleTokenRefreshResult> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, TokenEndpoint)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = _clientId,
                ["client_secret"] = _clientSecret,
                ["refresh_token"] = refreshToken,
                ["grant_type"] = "refresh_token"
            })
        };

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            return GoogleTokenRefreshResult.Failure(body);
        }

        using var json = JsonDocument.Parse(body);
        var accessToken = json.RootElement.GetProperty("access_token").GetString()!;
        var expiresIn = json.RootElement.GetProperty("expires_in").GetInt32();

        return GoogleTokenRefreshResult.Success(accessToken, expiresIn);
    }
}
```

- [ ] **Step 5: 執行測試確認通過**

Run: `dotnet test --filter GoogleTokenRefreshServiceTests`
Expected: 2 個測試全部 `Passed!`

- [ ] **Step 6: Commit**

```bash
git add src/EasyGoogleAuth.Web/Services/GoogleTokenRefreshResult.cs src/EasyGoogleAuth.Web/Services/GoogleTokenRefreshService.cs tests/EasyGoogleAuth.Web.Tests/Services/GoogleTokenRefreshServiceTests.cs
git commit -m "feat: 新增 GoogleTokenRefreshService 呼叫 Google Token Endpoint 換發 Access Token"
```

---

## Task 5: 設定 Google + Cookie 驗證（Program.cs / appsettings）

**Files:**
- Modify: `src/EasyGoogleAuth.Web/EasyGoogleAuth.Web.csproj`（加入 `Microsoft.AspNetCore.Authentication.Google` 套件）
- Modify: `src/EasyGoogleAuth.Web/Program.cs`
- Modify: `src/EasyGoogleAuth.Web/appsettings.json`

**Interfaces:**
- Consumes: `GoogleTokenRefreshService`（Task 4）
- Produces: 已註冊的 `CookieAuthenticationDefaults.AuthenticationScheme` 與 `GoogleDefaults.AuthenticationScheme`，供 Task 7 的 `AccountController` 呼叫 `Challenge(...)` 使用；`IConfiguration["Authentication:Google:ClientId"]` / `["Authentication:Google:ClientSecret"]` 設定鍵供 `GoogleTokenRefreshService` 與 `GoogleOptions` 共用

- [ ] **Step 1: 加入 Google 驗證套件**

Run:
```bash
dotnet add src/EasyGoogleAuth.Web/EasyGoogleAuth.Web.csproj package Microsoft.AspNetCore.Authentication.Google
```

- [ ] **Step 2: 在 appsettings.json 加入設定鍵（不含真實機密，但不可為空字串）**

Modify `src/EasyGoogleAuth.Web/appsettings.json`，在最外層物件加入：

```json
{
  "Authentication": {
    "Google": {
      "ClientId": "REPLACE_WITH_GOOGLE_CLIENT_ID",
      "ClientSecret": "REPLACE_WITH_GOOGLE_CLIENT_SECRET"
    }
  },
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft.AspNetCore": "Warning"
    }
  },
  "AllowedHosts": "*"
}
```

> **注意（實測發現）：** `AddGoogle()` 底層的 `OAuthOptions.Validate()` 會在**每一個請求**進入 `AuthenticationMiddleware` 時被觸發（不只是觸發 Google 登入時），若 `ClientId`/`ClientSecret` 為空字串會拋出 `ArgumentException`，導致整個網站任何路徑都回傳 500。因此這裡必須放非空白的佔位字串，而不能留空字串，才能讓專案在未設定真實憑證前仍可正常啟動與瀏覽。

- [ ] **Step 3: 用 User Secrets 設定真實 Google OAuth 憑證（手動步驟，需先在 Google Cloud Console 建立 OAuth 用戶端）**

Run（於 `src/EasyGoogleAuth.Web` 目錄下）：
```bash
dotnet user-secrets init
dotnet user-secrets set "Authentication:Google:ClientId" "<Google Cloud Console 取得的 Client ID>"
dotnet user-secrets set "Authentication:Google:ClientSecret" "<Google Cloud Console 取得的 Client Secret>"
```

若尚未申請憑證，可先跳過此步驟——專案仍可建置與啟動，只有實際觸發 Google 登入時才需要真實憑證。

- [ ] **Step 4: 覆寫 Program.cs，加入 Cookie + Google 驗證設定**

Replace `src/EasyGoogleAuth.Web/Program.cs` 全部內容為：

```csharp
using EasyGoogleAuth.Web.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.Google;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
builder.Services.AddHttpClient<GoogleTokenRefreshService>();

builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
    })
    .AddGoogle(options =>
    {
        options.ClientId = builder.Configuration["Authentication:Google:ClientId"] ?? string.Empty;
        options.ClientSecret = builder.Configuration["Authentication:Google:ClientSecret"] ?? string.Empty;
        options.SaveTokens = true;
        options.AccessType = "offline";
        options.Scope.Add("profile");
        options.Scope.Add("email");
        options.Events.OnRedirectToAuthorizationEndpoint = context =>
        {
            context.RedirectUri += "&prompt=consent";
            context.HttpContext.Response.Redirect(context.RedirectUri);
            return Task.CompletedTask;
        };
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

（`options.EventsType = typeof(TokenRefreshCookieEvents)` 會在 Task 6 加入，此時先不設定，避免參照到尚未建立的類別。）

> **注意（實測發現）：** `OnRedirectToAuthorizationEndpoint` 的預設委派本身就是「呼叫 `context.HttpContext.Response.Redirect(context.RedirectUri)`」；整個覆寫該委派時必須自己呼叫這行，否則等於把預設的重導向行為整個吃掉，觸發登入後會得到空白的 200 回應，而不是導向 Google 的重導向。

- [ ] **Step 5: 驗證建置與啟動成功**

Run: `dotnet build`
Expected: `Build succeeded.`

Run: `dotnet run --project src/EasyGoogleAuth.Web`
Expected: 主控台顯示 `Now listening on: https://localhost:xxxx`，瀏覽器造訪該網址可看到範本預設首頁（尚未套用登入保護，此為預期，Task 8 才會加上 `[Authorize]`）。按 Ctrl+C 停止。

- [ ] **Step 6: Commit**

```bash
git add src/EasyGoogleAuth.Web/EasyGoogleAuth.Web.csproj src/EasyGoogleAuth.Web/Program.cs src/EasyGoogleAuth.Web/appsettings.json
git commit -m "feat: 設定 Cookie + Google OAuth 驗證（SaveTokens/AccessType offline/prompt consent）"
```

---

## Task 6: TokenRefreshCookieEvents（自動重刷邏輯）

**Files:**
- Create: `src/EasyGoogleAuth.Web/Services/TokenRefreshCookieEvents.cs`
- Modify: `src/EasyGoogleAuth.Web/Program.cs`

**Interfaces:**
- Consumes: `TokenExpiryEvaluator.ShouldRefresh(...)`（Task 3）、`GoogleTokenRefreshService.RefreshAsync(...)`（Task 4）
- Produces: 註冊為 `CookieAuthenticationOptions.EventsType` 的 `TokenRefreshCookieEvents` 類別，於每次 Cookie 驗證時自動重刷即將過期的 Token

> 此類別直接操作 `CookieValidatePrincipalContext`（需要完整的 HttpContext/驗證管線），依設計文件測試策略，其邏輯透過已測試過的 `TokenExpiryEvaluator`（Task 3）組成，本身以手動端對端測試驗證（見 Task 8 完成後的整合測試步驟），不另外撰寫需要模擬 HttpContext 的單元測試。

- [ ] **Step 1: 實作 TokenRefreshCookieEvents**

Create `src/EasyGoogleAuth.Web/Services/TokenRefreshCookieEvents.cs`：

```csharp
using System.Globalization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace EasyGoogleAuth.Web.Services;

public sealed class TokenRefreshCookieEvents : CookieAuthenticationEvents
{
    private static readonly TimeSpan RefreshThreshold = TimeSpan.FromMinutes(5);

    private readonly GoogleTokenRefreshService _tokenRefreshService;
    private readonly ILogger<TokenRefreshCookieEvents> _logger;

    public TokenRefreshCookieEvents(GoogleTokenRefreshService tokenRefreshService, ILogger<TokenRefreshCookieEvents> logger)
    {
        _tokenRefreshService = tokenRefreshService;
        _logger = logger;
    }

    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        var expiresAtValue = context.Properties.GetTokenValue("expires_at");
        var refreshToken = context.Properties.GetTokenValue("refresh_token");

        if (refreshToken is null || expiresAtValue is null)
        {
            return;
        }

        if (!DateTimeOffset.TryParse(expiresAtValue, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var expiresAt))
        {
            return;
        }

        if (!TokenExpiryEvaluator.ShouldRefresh(expiresAt, DateTimeOffset.UtcNow, RefreshThreshold))
        {
            return;
        }

        var result = await _tokenRefreshService.RefreshAsync(refreshToken);

        if (!result.IsSuccess)
        {
            _logger.LogWarning("Google token refresh failed: {Error}", result.Error);
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return;
        }

        context.Properties.UpdateTokenValue("access_token", result.AccessToken!);
        context.Properties.UpdateTokenValue(
            "expires_at",
            DateTimeOffset.UtcNow.AddSeconds(result.ExpiresInSeconds).ToString("o", CultureInfo.InvariantCulture));

        context.ShouldRenew = true;
    }
}
```

- [ ] **Step 2: 在 Program.cs 註冊事件類別**

Modify `src/EasyGoogleAuth.Web/Program.cs`：

在 `builder.Services.AddHttpClient<GoogleTokenRefreshService>();` 之後加入：

```csharp
builder.Services.AddScoped<TokenRefreshCookieEvents>();
```

在 `.AddCookie(options => { options.LoginPath = "/Account/Login"; })` 內加入 `EventsType` 設定，修改為：

```csharp
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.EventsType = typeof(TokenRefreshCookieEvents);
    })
```

- [ ] **Step 3: 驗證建置成功**

Run: `dotnet build`
Expected: `Build succeeded.`（此任務無獨立單元測試，行為將於 Task 8 完成後以端對端方式驗證）

- [ ] **Step 4: Commit**

```bash
git add src/EasyGoogleAuth.Web/Services/TokenRefreshCookieEvents.cs src/EasyGoogleAuth.Web/Program.cs
git commit -m "feat: 新增 TokenRefreshCookieEvents 於 Cookie 驗證時自動重刷 Google Token"
```

---

## Task 7: AccountController + Login 畫面

**Files:**
- Create: `src/EasyGoogleAuth.Web/Controllers/AccountController.cs`
- Create: `src/EasyGoogleAuth.Web/Views/Account/Login.cshtml`

**Interfaces:**
- Consumes: `GoogleDefaults.AuthenticationScheme`、`CookieAuthenticationDefaults.AuthenticationScheme`（Task 5 已註冊）
- Produces: `GET /Account/Login`、`POST /Account/GoogleLogin`、`POST /Account/Logout` 三個路由，供 Task 8 的 `[Authorize]` 首頁在未登入時導向使用

- [ ] **Step 1: 實作 AccountController**

Create `src/EasyGoogleAuth.Web/Controllers/AccountController.cs`：

```csharp
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Mvc;

namespace EasyGoogleAuth.Web.Controllers;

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

Create `src/EasyGoogleAuth.Web/Views/Account/Login.cshtml`：

```cshtml
@{
    ViewData["Title"] = "登入";
}

<div class="text-center">
    <h1 class="display-5">EasyGoogleAuth 登入</h1>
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

Run: `dotnet run --project src/EasyGoogleAuth.Web`，瀏覽器造訪 `https://localhost:xxxx/Account/Login`，點擊「使用 Google 登入」。
Expected: 導向 Google 帳號選擇/同意畫面，且授權網址包含 `access_type=offline` 與 `prompt=consent`（可從瀏覽器網址列確認）。若尚未設定真實憑證，此步驟會顯示 Google 的用戶端設定錯誤，屬預期行為，待 Task 9 完成 Google Cloud Console 設定後補測。

- [ ] **Step 5: Commit**

```bash
git add src/EasyGoogleAuth.Web/Controllers/AccountController.cs src/EasyGoogleAuth.Web/Views/Account/Login.cshtml
git commit -m "feat: 新增 AccountController 與 Login 畫面（Google 登入/登出）"
```

---

## Task 8: HomeController + 受保護首頁（使用者資訊、Token 到期倒數、手動重刷）

**Files:**
- Modify: `src/EasyGoogleAuth.Web/Controllers/HomeController.cs`
- Modify: `src/EasyGoogleAuth.Web/Views/Home/Index.cshtml`
- Modify: `src/EasyGoogleAuth.Web/Views/Shared/_Layout.cshtml`
- Delete: `src/EasyGoogleAuth.Web/Views/Home/Privacy.cshtml`
- Create: `src/EasyGoogleAuth.Web/Models/HomeIndexViewModel.cs`

**Interfaces:**
- Consumes: `GoogleTokenRefreshService.RefreshAsync(...)`（Task 4）、`CookieAuthenticationDefaults.AuthenticationScheme`（Task 5）
- Produces: `[Authorize]` 保護的 `GET /`（`Home/Index`）與 `POST /Home/RefreshToken`，最終使用者可見畫面

- [ ] **Step 1: 建立 HomeIndexViewModel**

Create `src/EasyGoogleAuth.Web/Models/HomeIndexViewModel.cs`：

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
        var expiresAtValue = authenticateResult.Properties?.GetTokenValue("expires_at");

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

Replace `src/EasyGoogleAuth.Web/Controllers/HomeController.cs` 全部內容為：

```csharp
using System.Diagnostics;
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
    private readonly GoogleTokenRefreshService _tokenRefreshService;

    public HomeController(GoogleTokenRefreshService tokenRefreshService)
    {
        _tokenRefreshService = tokenRefreshService;
    }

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
        var refreshToken = authenticateResult.Properties?.GetTokenValue("refresh_token");

        if (refreshToken is not null)
        {
            var result = await _tokenRefreshService.RefreshAsync(refreshToken);

            if (result.IsSuccess)
            {
                var properties = authenticateResult.Properties!;
                properties.UpdateTokenValue("access_token", result.AccessToken!);
                properties.UpdateTokenValue(
                    "expires_at",
                    DateTimeOffset.UtcNow.AddSeconds(result.ExpiresInSeconds).ToString("o", System.Globalization.CultureInfo.InvariantCulture));

                await HttpContext.SignInAsync(
                    CookieAuthenticationDefaults.AuthenticationScheme,
                    authenticateResult.Principal!,
                    properties);
            }
        }

        return RedirectToAction("Index");
    }

    [AllowAnonymous]
    [Route("/Home/Error")]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
```

`Error` action 對應 `app.UseExceptionHandler("/Home/Error")`（Task 5 已設定），保留範本產生的 `Views/Shared/Error.cshtml` 與 `Models/ErrorViewModel.cs` 不變，僅在此重新掛上對應的 action。

- [ ] **Step 3: 覆寫 Home/Index 畫面**

Replace `src/EasyGoogleAuth.Web/Views/Home/Index.cshtml` 全部內容為：

```cshtml
@model EasyGoogleAuth.Web.Models.HomeIndexViewModel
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

Replace `src/EasyGoogleAuth.Web/Views/Shared/_Layout.cshtml` 全部內容為：

```cshtml
<!DOCTYPE html>
<html lang="zh-Hant">
<head>
    <meta charset="utf-8" />
    <meta name="viewport" content="width=device-width, initial-scale=1.0" />
    <title>@ViewData["Title"] - EasyGoogleAuth</title>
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

刪除檔案 `src/EasyGoogleAuth.Web/Views/Home/Privacy.cshtml`（範本產生的頁面，本專案不使用；`HomeController` 已在 Step 2 被整個取代，不再包含 `Privacy` action）。

- [ ] **Step 6: 驗證建置成功**

Run: `dotnet build`
Expected: `Build succeeded.`

- [ ] **Step 7: 端對端手動驗證完整登入 + 重刷流程（需已設定真實 Google OAuth 憑證）**

Run: `dotnet run --project src/EasyGoogleAuth.Web`
1. 瀏覽器造訪 `https://localhost:xxxx/`
   Expected: 未登入 → 自動導向 `/Account/Login`
2. 點擊「使用 Google 登入」，完成 Google 帳號授權
   Expected: 導回首頁，顯示姓名、Email、頭像與 Access Token 到期時間倒數
3. 點擊「手動重刷 Token」
   Expected: 頁面重新載入，Token 到期時間更新為新的到期時間（比原本晚）
4. 點擊「登出」
   Expected: 導回 `/Account/Login`，再次造訪 `/` 需重新登入

- [ ] **Step 8: Commit**

```bash
git add -A src/EasyGoogleAuth.Web/Controllers/HomeController.cs src/EasyGoogleAuth.Web/Views/Home src/EasyGoogleAuth.Web/Views/Shared/_Layout.cshtml src/EasyGoogleAuth.Web/Models/HomeIndexViewModel.cs
git commit -m "feat: 新增受保護首頁，顯示使用者資訊、Token 到期倒數與手動重刷按鈕"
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

ASP.NET Core (.NET 10) MVC 專案，示範 Google OAuth 第三方登入，
以及 Access Token / Refresh Token 的伺服器端儲存與自動、手動重刷行為。

設計文件：`docs/superpowers/specs/2026-07-11-google-auth-design.md`
實作計畫：`docs/superpowers/plans/2026-07-11-google-auth-login.md`

## 建立 Google OAuth 用戶端

1. 前往 [Google Cloud Console](https://console.cloud.google.com/) 建立專案（若尚未建立）
2. 進入「API 和服務」→「憑證」→「建立憑證」→「OAuth 用戶端 ID」
3. 應用程式類型選擇「網頁應用程式」
4. 在「已授權的重新導向 URI」加入：`https://localhost:{你的本機連接埠}/signin-google`
5. 建立完成後取得 `Client ID` 與 `Client Secret`

## 設定機密資訊（User Secrets）

於 `src/EasyGoogleAuth.Web` 目錄下執行：

```bash
dotnet user-secrets init
dotnet user-secrets set "Authentication:Google:ClientId" "<你的 Client ID>"
dotnet user-secrets set "Authentication:Google:ClientSecret" "<你的 Client Secret>"
```

## 執行專案

```bash
dotnet run --project src/EasyGoogleAuth.Web
```

瀏覽器造訪主控台顯示的 `https://localhost:xxxx`，會自動導向登入頁。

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
