# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project overview

ASP.NET Core (.NET 11) MVC learning project demonstrating Google OAuth third-party login. Google is used only for one-time identity retrieval (email/name/picture) — the application itself issues and manages its own Access Token and Refresh Token after login, rather than storing or refreshing Google's own tokens.

Full design rationale and history live in:
- `docs/superpowers/specs/2026-07-11-google-auth-design.md` — architecture, token lifecycle model, known pitfalls
- `docs/superpowers/plans/2026-07-11-google-auth-login.md` — task-by-task build recipe with exact code

Keep `README.md` (English) and `README.zh-TW.md` (Traditional Chinese) in sync.

Read the design doc before making architectural changes to auth/token behavior — it documents *why* things are structured this way, not just what the code does.

## Commands

Solution uses the new `.slnx` format (`GHLearning.GoogleAuthSample.slnx`), not a traditional `.sln` file.

```bash
# Build
dotnet build

# Run all tests
dotnet test

# Run a single test class
dotnet test --filter TokenExpiryEvaluatorTests

# Run a single test method
dotnet test --filter "FullyQualifiedName~AppTokenCookieEventsTests.ValidatePrincipal_RenewsToken_WhenAccessTokenAlreadyExpired"

# Run the web app
dotnet run --project src/GHLearning.GoogleAuthSample.Web
```

Before first run, set real Google OAuth credentials via User Secrets (see README.md "Create a Google OAuth client" section) — `src/GHLearning.GoogleAuthSample.Web/appsettings.json` only holds non-empty placeholder strings, never real secrets.

## Architecture

### Token lifecycle model

Two distinct roles, both implemented without any database or distributed cache — everything lives in the ASP.NET Core authentication cookie's `AuthenticationProperties`:

| Role | Implementation | Lifetime |
|---|---|---|
| Access Token | Self-issued by `AppAccessTokenIssuer`, stored under cookie keys `app_access_token` / `app_access_token_expires_at` | `AppAccessTokenIssuer.AccessTokenLifetime` (currently tuned down for manual testing — check the constant, don't assume 15 minutes) |
| Refresh Token | The cookie itself — no separate token exists | `CookieAuthenticationOptions.ExpireTimeSpan` + `SlidingExpiration = true` in `Program.cs` (currently tuned down for manual testing) |

Access Token expiry only triggers a silent local reissue (no network call, cannot fail). Refresh Token expiry (the cookie itself expiring or being absent) is the only thing that forces a full Google re-login — `[Authorize]` naturally redirects to `/Account/Login` when the cookie is gone.

### Key components

- `Program.cs` — wires up Cookie auth (`EventsType = typeof(AppTokenCookieEvents)`, `ExpireTimeSpan`, `SlidingExpiration`) and Google OAuth (`ClientId`/`ClientSecret`/`Scope` only — no `SaveTokens`, `AccessType`, or consent-prompt overrides, since Google's own tokens are never kept).
- `Services/AppAccessTokenIssuer.cs` — pure, static, no DI: `Issue(DateTimeOffset now) -> (string Token, DateTimeOffset ExpiresAt)`.
- `Services/TokenExpiryEvaluator.cs` — pure, static: `ShouldRefresh(expiresAt, now, threshold) -> bool`.
- `Services/AppTokenCookieEvents.cs` — `CookieAuthenticationEvents` subclass. `SigningIn` issues the initial Access Token at login (must use `Properties.StoreTokens(...)`, not `UpdateTokenValue`, because the token list is empty at that point — `UpdateTokenValue` only updates existing keys and silently no-ops otherwise). `ValidatePrincipal` runs on every request and silently reissues via `TokenExpiryEvaluator.ShouldRefresh(expiresAt, now, TimeSpan.Zero)`.
- `Controllers/AccountController.cs` — `Login` / `GoogleLogin` (`Challenge(GoogleDefaults.AuthenticationScheme)`) / `Logout`.
- `Controllers/HomeController.cs` — `[Authorize]`-protected `Index` and `RefreshToken` (manual reissue button for observing the lifecycle).
- `Models/HomeIndexViewModel.cs` — builds the view model from an `AuthenticateResult`.

### Testing approach

No mocking framework (no Moq/NSubstitute) — the codebase deliberately hand-builds the minimal ASP.NET Core objects needed:
- `AppTokenCookieEvents` tests construct `CookieSigningInContext` / `CookieValidatePrincipalContext` directly with `NullLogger<T>.Instance`. This only works because the implementation never calls anything requiring `HttpContext.RequestServices` (e.g. no `SignOutAsync`) — if you add such a call, this testing approach breaks and needs reconsidering.
- `HomeIndexViewModelTests` construct `AuthenticateResult`/`AuthenticationTicket` manually rather than mocking.
- `AccountController`/`HomeController` are tested through the real pipeline with `WebApplicationFactory` (`IsolatedAppFactory`), still without a mocking library.
- Tests must stay isolated: never connect to Google or any other external service. Assert the redirect to Google instead of following it.
- Keep line coverage at 80% or above, and make sure `dotnet build` succeeds without new warnings.

## Known pitfalls (from prior debugging sessions)

- **`Google:ClientId`/`Google:ClientSecret` must never be empty strings** in `appsettings.json`. `OAuthOptions.Validate()` runs on *every* request through the auth middleware (not just when Google login is triggered), and throws on empty values — this takes down the entire site with 500s on every route, not just login. Use non-empty placeholder strings (`REPLACE_WITH_GOOGLE_CLIENT_ID`) and override via User Secrets or `launchSettings.json` env vars for real values.
- **Google Cloud Console's Authorized redirect URI must exactly match the actual runtime URL** (scheme + host + port) + `/signin-google`, character-for-character, or you get `redirect_uri_mismatch`. The port comes from `src/GHLearning.GoogleAuthSample.Web/Properties/launchSettings.json` (gitignored, varies per machine) — don't assume a fixed port when writing docs or instructions.
- **If overriding `GoogleOptions.Events.OnRedirectToAuthorizationEndpoint` (or any similar full-delegate override)**, remember the default delegate itself performs the redirect (`context.HttpContext.Response.Redirect(...)`). Replacing the whole delegate without calling that yourself silently swallows the redirect, producing an empty 200 instead of a redirect to Google. (Not currently used in this codebase, but bit us during earlier iteration.)
- **.NET 10's `CookieSigningInContext` constructor takes an extra `CookieOptions` parameter** compared to older docs/examples — `new CookieSigningInContext(httpContext, scheme, options, principal, properties, cookieOptions)`.
