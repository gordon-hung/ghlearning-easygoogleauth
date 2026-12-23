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
