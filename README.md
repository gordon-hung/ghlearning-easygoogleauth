# ghlearning-google-auth-sample

[![.NET](https://github.com/gordon-hung/ghlearning-google-auth-sample/actions/workflows/dotnet.yml/badge.svg)](https://github.com/gordon-hung/ghlearning-google-auth-sample/actions/workflows/dotnet.yml) [![Ask DeepWiki](https://deepwiki.com/badge.svg)](https://deepwiki.com/gordon-hung/ghlearning-google-auth-sample) [![codecov](https://codecov.io/gh/gordon-hung/ghlearning-google-auth-sample/graph/badge.svg?token=DdVkrafzsW)](https://codecov.io/gh/gordon-hung/ghlearning-google-auth-sample)

**English** | [繁體中文](README.zh-TW.md)

An ASP.NET Core (.NET 11) MVC project that demonstrates third-party sign-in with Google OAuth.
Google is used only once, to obtain the user's identity (email / name / picture).
After sign-in the application issues and manages its own tokens:

| Token | What it is | Lifetime in the code | Original design |
|-------|------------|----------------------|-----------------|
| Access Token | Issued by the application; silently reissued on the next request after it expires | 1 minute | 15 minutes |
| Refresh Token | The authentication cookie itself; sliding expiration while the user is active | 5 minutes | 1 day |

When the cookie has expired or is missing, the user has to go through the full Google sign-in again.

> The lifetimes are currently shortened so that refresh and expiry are easy to observe by hand.
> To change them, edit `AccessTokenLifetime` in `src/GHLearning.GoogleAuthSample.Web/Services/AppAccessTokenIssuer.cs`
> and `ExpireTimeSpan` in `src/GHLearning.GoogleAuthSample.Web/Program.cs`.

Design document (Chinese): [`docs/superpowers/specs/2026-07-11-google-auth-design.md`](docs/superpowers/specs/2026-07-11-google-auth-design.md)
Implementation plan (Chinese): [`docs/superpowers/plans/2026-07-11-google-auth-login.md`](docs/superpowers/plans/2026-07-11-google-auth-login.md)

## Create a Google OAuth client

1. Open the [Google Cloud Console](https://console.cloud.google.com/) and create a project if you do not have one
2. Go to "APIs & Services" → "Credentials" → "Create credentials" → "OAuth client ID"
3. Choose "Web application" as the application type
4. Under "Authorized redirect URIs", add `{the URL you actually run on}/signin-google`
   (see `applicationUrl` in `src/GHLearning.GoogleAuthSample.Web/Properties/launchSettings.json`,
   for example `https://localhost:7252/signin-google`. That file is not in version control, so the port can differ per machine or after scaffolding again.
   It **must match the URL in the browser character for character**, otherwise Google returns `redirect_uri_mismatch`)
5. Copy the `Client ID` and `Client Secret`

## Configure secrets (User Secrets)

Run in `src/GHLearning.GoogleAuthSample.Web`:

```bash
dotnet user-secrets init
dotnet user-secrets set "Google:ClientId" "<your Client ID>"
dotnet user-secrets set "Google:ClientSecret" "<your Client Secret>"
```

Without them, the placeholder strings in `appsettings.json` still let the project start and serve pages;
only an actual Google sign-in fails, because the client does not exist.

## Run

```bash
dotnet run --project src/GHLearning.GoogleAuthSample.Web
```

Open the URL shown in the console; you are redirected to the sign-in page.

## Test

```bash
dotnet test
```
