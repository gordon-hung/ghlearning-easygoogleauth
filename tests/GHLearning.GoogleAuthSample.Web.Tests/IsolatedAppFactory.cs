using System.Globalization;
using System.Net;
using System.Security.Claims;
using System.Text.RegularExpressions;
using GHLearning.GoogleAuthSample.Web.Controllers;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GHLearning.GoogleAuthSample.Web.Tests;

/// <summary>
/// Hosts the real pipeline in memory with fake Google credentials. Redirects are never followed, so Google is not contacted.
/// </summary>
public sealed partial class IsolatedAppFactory(string environment = "Development") : WebApplicationFactory<HomeController>
{
    public const string ClientId = "test-client-id";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
        => builder
            .UseEnvironment(environment)
            .UseSetting("Google:ClientId", ClientId)
            .UseSetting("Google:ClientSecret", "test-client-secret")
            .ConfigureTestServices(services => services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider()));

    public HttpClient CreateIsolatedClient()
        => CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost")
        });

    /// <summary>
    /// Builds the cookie the application would have issued after a Google login.
    /// </summary>
    public string CreateSessionCookie(string token, DateTimeOffset tokenExpiresAt)
    {
        var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.Name, "Test User"),
                new Claim(ClaimTypes.Email, "user@example.test"),
                new Claim("urn:google:picture", "https://picture.invalid/user.png")
            ],
            CookieAuthenticationDefaults.AuthenticationScheme);
        var properties = new AuthenticationProperties
        {
            IssuedUtc = DateTimeOffset.UtcNow,
            ExpiresUtc = DateTimeOffset.UtcNow.AddMinutes(5)
        };
        properties.StoreTokens(
        [
            new AuthenticationToken { Name = "app_access_token", Value = token },
            new AuthenticationToken
            {
                Name = "app_access_token_expires_at",
                Value = tokenExpiresAt.ToString("o", CultureInfo.InvariantCulture)
            }
        ]);

        var options = GetCookieOptions();
        var ticket = new AuthenticationTicket(
            new ClaimsPrincipal(identity),
            properties,
            CookieAuthenticationDefaults.AuthenticationScheme);
        return $"{options.Cookie.Name}={options.TicketDataFormat.Protect(ticket)}";
    }

    /// <summary>
    /// Reads the session cookie from a response, or null when none was issued.
    /// </summary>
    public AuthenticationTicket? ReadSession(HttpResponseMessage response)
    {
        var options = GetCookieOptions();
        var prefix = $"{options.Cookie.Name}=";
        var cookie = GetCookies(response).SingleOrDefault(x => x.StartsWith(prefix, StringComparison.Ordinal));
        return cookie is null ? null : options.TicketDataFormat.Unprotect(cookie[prefix.Length..]);
    }

    /// <summary>
    /// Loads a page and returns its antiforgery form token with the cookies needed to post it back.
    /// </summary>
    public static async Task<(string FormToken, string Cookies)> GetAntiforgeryAsync(HttpClient client, string path, string? sessionCookie = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (sessionCookie is not null)
        {
            request.Headers.Add("Cookie", sessionCookie);
        }

        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var formToken = AntiforgeryToken().Match(await response.Content.ReadAsStringAsync()).Groups[1].Value;
        var antiforgeryCookie = GetCookies(response).Single(x => x.StartsWith(".AspNetCore.Antiforgery", StringComparison.Ordinal));
        return (formToken, sessionCookie is null ? antiforgeryCookie : $"{sessionCookie}; {antiforgeryCookie}");
    }

    public static HttpRequestMessage CreatePost(string path, string formToken, string cookies, string? returnUrl = null)
    {
        var fields = new Dictionary<string, string> { ["__RequestVerificationToken"] = formToken };
        if (returnUrl is not null)
        {
            fields["returnUrl"] = returnUrl;
        }

        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new FormUrlEncodedContent(fields) };
        request.Headers.Add("Cookie", cookies);
        return request;
    }

    private static IEnumerable<string> GetCookies(HttpResponseMessage response)
        => response.Headers.TryGetValues("Set-Cookie", out var values) ? values.Select(x => x.Split(';')[0]) : [];

    private CookieAuthenticationOptions GetCookieOptions()
        => Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(CookieAuthenticationDefaults.AuthenticationScheme);

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex AntiforgeryToken();
}
