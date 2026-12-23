using System.Diagnostics;
using GHLearning.GoogleAuthSample.Web.Models;
using GHLearning.GoogleAuthSample.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GHLearning.GoogleAuthSample.Web.Controllers;

[Authorize]
public class HomeController : Controller
{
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
        var properties = authenticateResult.Properties;

        if (properties is not null)
        {
            var (token, expiresAt) = AppAccessTokenIssuer.Issue(DateTimeOffset.UtcNow);
            properties.UpdateTokenValue("app_access_token", token);
            properties.UpdateTokenValue(
                "app_access_token_expires_at",
                expiresAt.ToString("o", System.Globalization.CultureInfo.InvariantCulture));

            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                authenticateResult.Principal!,
                properties);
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
