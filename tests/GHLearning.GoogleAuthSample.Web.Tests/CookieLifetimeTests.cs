using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GHLearning.GoogleAuthSample.Web.Tests;

public class CookieLifetimeTests
{
    [Fact]
    public async Task Cookie_LastsOneDayWithSlidingExpiration()
    {
        await using var factory = new IsolatedAppFactory();

        var options = factory.Services
            .GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(CookieAuthenticationDefaults.AuthenticationScheme);

        Assert.Equal(TimeSpan.FromDays(1), options.ExpireTimeSpan);
        Assert.True(options.SlidingExpiration);
    }
}
