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
