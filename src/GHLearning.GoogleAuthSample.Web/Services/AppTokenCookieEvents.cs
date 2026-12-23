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
