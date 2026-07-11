using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using EasyGoogleAuth.Web.Services;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace EasyGoogleAuth.Web.Tests.Services;

public class GoogleTokenRefreshServiceTests
{
    private static IConfiguration BuildConfiguration()
    {
        var settings = new Dictionary<string, string?>
        {
            ["Authentication:Google:ClientId"] = "test-client-id",
            ["Authentication:Google:ClientSecret"] = "test-client-secret"
        };

        return new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
    }

    [Fact]
    public async Task RefreshAsync_ReturnsSuccessResult_WhenGoogleRespondsWithAccessToken()
    {
        var responseJson = JsonSerializer.Serialize(new { access_token = "new-access-token", expires_in = 3599 });
        var handler = new FakeHttpMessageHandler(HttpStatusCode.OK, responseJson);
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://oauth2.googleapis.com") };
        var service = new GoogleTokenRefreshService(httpClient, BuildConfiguration());

        var result = await service.RefreshAsync("fake-refresh-token");

        Assert.True(result.IsSuccess);
        Assert.Equal("new-access-token", result.AccessToken);
        Assert.Equal(3599, result.ExpiresInSeconds);
        Assert.Equal("refresh_token", handler.CapturedFormValues!["grant_type"]);
        Assert.Equal("fake-refresh-token", handler.CapturedFormValues["refresh_token"]);
        Assert.Equal("test-client-id", handler.CapturedFormValues["client_id"]);
        Assert.Equal("test-client-secret", handler.CapturedFormValues["client_secret"]);
    }

    [Fact]
    public async Task RefreshAsync_ReturnsFailureResult_WhenGoogleRespondsWithInvalidGrant()
    {
        var responseJson = JsonSerializer.Serialize(new { error = "invalid_grant", error_description = "Token has been revoked" });
        var handler = new FakeHttpMessageHandler(HttpStatusCode.BadRequest, responseJson);
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://oauth2.googleapis.com") };
        var service = new GoogleTokenRefreshService(httpClient, BuildConfiguration());

        var result = await service.RefreshAsync("revoked-refresh-token");

        Assert.False(result.IsSuccess);
        Assert.Contains("invalid_grant", result.Error);
    }

    private sealed class FakeHttpMessageHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _statusCode;
        private readonly string _responseBody;

        public IDictionary<string, string>? CapturedFormValues { get; private set; }

        public FakeHttpMessageHandler(HttpStatusCode statusCode, string responseBody)
        {
            _statusCode = statusCode;
            _responseBody = responseBody;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Content is not null)
            {
                var raw = await request.Content.ReadAsStringAsync(cancellationToken);
                CapturedFormValues = raw
                    .Split('&')
                    .Select(pair => pair.Split('='))
                    .ToDictionary(
                        parts => Uri.UnescapeDataString(parts[0]),
                        parts => Uri.UnescapeDataString(parts[1]));
            }

            return new HttpResponseMessage(_statusCode)
            {
                Content = new StringContent(_responseBody, Encoding.UTF8, "application/json")
            };
        }
    }
}
