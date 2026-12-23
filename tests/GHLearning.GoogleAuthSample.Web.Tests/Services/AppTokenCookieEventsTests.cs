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
