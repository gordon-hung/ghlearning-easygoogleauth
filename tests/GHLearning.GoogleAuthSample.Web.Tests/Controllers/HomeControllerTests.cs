using System.Net;
using Microsoft.AspNetCore.Authentication;

namespace GHLearning.GoogleAuthSample.Web.Tests.Controllers;

public class HomeControllerTests
{
    [Fact]
    public async Task Index_RedirectsToLogin_WhenAnonymous()
    {
        await using var factory = new IsolatedAppFactory();
        using var client = factory.CreateIsolatedClient();

        using var response = await client.GetAsync("/");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Account/Login", response.Headers.Location?.AbsolutePath);
    }

    [Fact]
    public async Task Index_ShowsTheProfile_WhenSignedIn()
    {
        await using var factory = new IsolatedAppFactory();
        using var client = factory.CreateIsolatedClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.Add("Cookie", factory.CreateSessionCookie("token", DateTimeOffset.UtcNow.AddMinutes(1)));

        using var response = await client.SendAsync(request);
        var page = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Test User", page);
        Assert.Contains("user@example.test", page);
        Assert.Contains("https://picture.invalid/user.png", page);
        Assert.Null(factory.ReadSession(response));
    }

    [Fact]
    public async Task Index_ReissuesTheAccessToken_WhenItHasExpired()
    {
        await using var factory = new IsolatedAppFactory();
        using var client = factory.CreateIsolatedClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.Add("Cookie", factory.CreateSessionCookie("expired-token", DateTimeOffset.UtcNow.AddMinutes(-1)));

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var token = factory.ReadSession(response)?.Properties.GetTokenValue("app_access_token");
        Assert.False(string.IsNullOrEmpty(token));
        Assert.NotEqual("expired-token", token);
    }

    [Fact]
    public async Task RefreshToken_IssuesANewToken_AndReturnsHome()
    {
        await using var factory = new IsolatedAppFactory();
        using var client = factory.CreateIsolatedClient();
        var session = factory.CreateSessionCookie("original-token", DateTimeOffset.UtcNow.AddMinutes(1));
        var (formToken, cookies) = await IsolatedAppFactory.GetAntiforgeryAsync(client, "/", session);

        using var request = IsolatedAppFactory.CreatePost("/Home/RefreshToken", formToken, cookies);
        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/", response.Headers.Location?.OriginalString);
        var token = factory.ReadSession(response)?.Properties.GetTokenValue("app_access_token");
        Assert.False(string.IsNullOrEmpty(token));
        Assert.NotEqual("original-token", token);
    }

    [Fact]
    public async Task Error_IsAvailableAnonymously_InProduction()
    {
        await using var factory = new IsolatedAppFactory("Production");
        using var client = factory.CreateIsolatedClient();

        using var response = await client.GetAsync("/Home/Error");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Request ID:", await response.Content.ReadAsStringAsync());
        Assert.True(response.Headers.CacheControl?.NoStore);
    }
}
