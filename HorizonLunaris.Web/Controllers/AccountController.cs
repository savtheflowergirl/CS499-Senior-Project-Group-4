using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using HorizonLunaris.Web.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HorizonLunaris.Web.Controllers;

public class AccountController(
    IHttpClientFactory httpClientFactory) : Controller
{
    [AllowAnonymous]
    [HttpGet]
    public async Task<IActionResult> Login()
    {
        if (User.Identity?.IsAuthenticated == true)
            return Redirect("/");

        if (await NeedsInitialSetupAsync())
            return RedirectToAction(nameof(FirstTimeSetup));

        return View(new LoginViewModel());
    }

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var client = httpClientFactory.CreateClient("HorizonLunarisApi");

        HttpResponseMessage response;

        try
        {
            response = await client.PostAsJsonAsync(
                "api/auth/login",
                new
                {
                    email = model.Email,
                    password = model.Password
                });
        }
        catch (HttpRequestException)
        {
            ModelState.AddModelError(
                "",
                "Unable to connect to the authentication server.");

            return View(model);
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                ModelState.AddModelError(
                    "",
                    "Invalid email or password.");

                return View(model);
            }

            if (!response.IsSuccessStatusCode)
            {
                ModelState.AddModelError(
                    "",
                    "Login failed. Please try again.");

                return View(model);
            }

            var user = await response.Content
                .ReadFromJsonAsync<LoginResponse>();

            if (user is null)
            {
                ModelState.AddModelError(
                    "",
                    "Unable to read account information.");

                return View(model);
            }

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, user.UserId.ToString()),
                new(ClaimTypes.Name, user.Name),
                new(ClaimTypes.Email, user.Email),
                new(ClaimTypes.Role, user.Role)
            };

            var identity = new ClaimsIdentity(
                claims,
                CookieAuthenticationDefaults.AuthenticationScheme);

            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(identity));

            return Redirect("/");
        }
    }

    [AllowAnonymous]
    [HttpGet]
    public async Task<IActionResult> FirstTimeSetup()
    {
        if (User.Identity?.IsAuthenticated == true)
            return Redirect("/");

        if (!await NeedsInitialSetupAsync())
            return RedirectToAction(nameof(Login));

        return View(new FirstTimeSetupViewModel());
    }

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> FirstTimeSetup(FirstTimeSetupViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var client = httpClientFactory.CreateClient("HorizonLunarisApi");
        HttpResponseMessage response;

        try
        {
            response = await client.PostAsJsonAsync(
                "api/auth/first-time-setup",
                new
                {
                    email = model.Email,
                    password = model.Password
                });
        }
        catch (HttpRequestException)
        {
            ModelState.AddModelError(
                "",
                "Unable to connect to the authentication server.");

            return View(model);
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.Forbidden)
            {
                return RedirectToAction(nameof(Login));
            }

            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                ModelState.AddModelError(
                    "",
                    "Only a valid Admin email address can complete first-time setup.");

                return View(model);
            }

            if (!response.IsSuccessStatusCode)
            {
                ModelState.AddModelError(
                    "",
                    "First-time setup failed. Please check your details and try again.");

                return View(model);
            }

            var user = await response.Content
                .ReadFromJsonAsync<LoginResponse>();

            if (user is null)
            {
                ModelState.AddModelError(
                    "",
                    "Unable to read account information.");

                return View(model);
            }

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, user.UserId.ToString()),
                new(ClaimTypes.Name, user.Name),
                new(ClaimTypes.Email, user.Email),
                new(ClaimTypes.Role, user.Role)
            };

            var identity = new ClaimsIdentity(
                claims,
                CookieAuthenticationDefaults.AuthenticationScheme);

            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(identity));

            return Redirect("/UserRoles");
        }
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(
            CookieAuthenticationDefaults.AuthenticationScheme);

        return RedirectToAction(nameof(Login));
    }

    [AllowAnonymous]
    public IActionResult Denied()
    {
        return Content("Access denied.");
    }

    private async Task<bool> NeedsInitialSetupAsync()
    {
        try
        {
            var client = httpClientFactory.CreateClient("HorizonLunarisApi");
            var status = await client.GetFromJsonAsync<SetupStatusResponse>("api/auth/setup-status");
            return status?.NeedsSetup == true;
        }
        catch
        {
            return false;
        }
    }

    private sealed record SetupStatusResponse(bool NeedsSetup);

    private sealed record LoginResponse(
        int UserId,
        string Name,
        string Email,
        string Role);
}
