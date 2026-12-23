using System.Net;

namespace GHLearning.GoogleAuthSample.Web.Tests.Controllers;

public class AccountControllerTests
{
    [Fact]
    public async Task Login_ShowsTheGoogleForm_WithTheReturnUrl()
    {
        await using var factory = new IsolatedAppFactory();
        using var client = factory.CreateIsolatedClient();

        var page = await client.GetStringAsync("/Account/Login?returnUrl=%2Fsomewhere");

        Assert.Contains("action=\"/Account/GoogleLogin\"", page);
        Assert.Contains("value=\"/somewhere\"", page);
    }

    [Fact]
    public async Task Login_RedirectsHome_WhenAlreadySignedIn()
    {
        await using var factory = new IsolatedAppFactory();
        using var client = factory.CreateIsolatedClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/Account/Login");
        request.Headers.Add("Cookie", factory.CreateSessionCookie("token", DateTimeOffset.UtcNow.AddMinutes(1)));

        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task GoogleLogin_ChallengesGoogle_WithTheConfiguredClient()
    {
        await using var factory = new IsolatedAppFactory();
        using var client = factory.CreateIsolatedClient();
        var (formToken, cookies) = await IsolatedAppFactory.GetAntiforgeryAsync(client, "/Account/Login");

        using var request = IsolatedAppFactory.CreatePost("/Account/GoogleLogin", formToken, cookies, "/");
        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!;
        Assert.Equal("accounts.google.com", location.Host);
        Assert.Contains($"client_id={IsolatedAppFactory.ClientId}", location.Query);
        Assert.Contains("signin-google", location.Query);
        Assert.Contains("profile", location.Query);
        Assert.Contains("email", location.Query);
    }

    [Fact]
    public async Task GoogleLogin_IsRejected_WithoutAntiforgeryToken()
    {
        await using var factory = new IsolatedAppFactory();
        using var client = factory.CreateIsolatedClient();

        using var response = await client.PostAsync("/Account/GoogleLogin", new FormUrlEncodedContent([]));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Logout_ClearsTheSessionCookie()
    {
        await using var factory = new IsolatedAppFactory();
        using var client = factory.CreateIsolatedClient();
        var session = factory.CreateSessionCookie("token", DateTimeOffset.UtcNow.AddMinutes(1));
        var (formToken, cookies) = await IsolatedAppFactory.GetAntiforgeryAsync(client, "/", session);

        using var request = IsolatedAppFactory.CreatePost("/Account/Logout", formToken, cookies);
        using var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Account/Login", response.Headers.Location?.OriginalString);
        Assert.Contains(response.Headers.GetValues("Set-Cookie"), x => x.StartsWith(".AspNetCore.Cookies=;", StringComparison.Ordinal));
    }
}
