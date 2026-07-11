using System.Diagnostics;
using EasyGoogleAuth.Web.Models;
using EasyGoogleAuth.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EasyGoogleAuth.Web.Controllers;

[Authorize]
public class HomeController : Controller
{
    private readonly GoogleTokenRefreshService _tokenRefreshService;

    public HomeController(GoogleTokenRefreshService tokenRefreshService)
    {
        _tokenRefreshService = tokenRefreshService;
    }

    public async Task<IActionResult> Index()
    {
        var authenticateResult = await HttpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        var model = HomeIndexViewModel.FromAuthenticateResult(authenticateResult);
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RefreshToken()
    {
        var authenticateResult = await HttpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        var refreshToken = authenticateResult.Properties?.GetTokenValue("refresh_token");

        if (refreshToken is not null)
        {
            var result = await _tokenRefreshService.RefreshAsync(refreshToken);

            if (result.IsSuccess)
            {
                var properties = authenticateResult.Properties!;
                properties.UpdateTokenValue("access_token", result.AccessToken!);
                properties.UpdateTokenValue(
                    "expires_at",
                    DateTimeOffset.UtcNow.AddSeconds(result.ExpiresInSeconds).ToString("o", System.Globalization.CultureInfo.InvariantCulture));

                await HttpContext.SignInAsync(
                    CookieAuthenticationDefaults.AuthenticationScheme,
                    authenticateResult.Principal!,
                    properties);
            }
        }

        return RedirectToAction("Index");
    }

    [AllowAnonymous]
    [Route("/Home/Error")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
