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
