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
