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
