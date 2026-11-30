using HorizonLunaris.Contracts;
using HorizonLunaris.Data;
using HorizonLunaris.Domain.Entities;
using HorizonLunaris.Domain.Enums;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace HorizonLunaris.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(
    HorizonLunarisDbContext db,
    IPasswordHasher<User> passwordHasher,
    IAntiforgery antiforgery) : ControllerBase
{
    // Check if an Admin password still needs to be configured
    [AllowAnonymous]
    [HttpGet("setup-status")]
    public async Task<IActionResult> GetSetupStatus(CancellationToken ct)
    {
        var adminConfigured = await db.Users.AnyAsync(
            u => u.Role == UserRole.Admin && !string.IsNullOrEmpty(u.PasswordHash),
            ct);

        return Ok(new { needsSetup = !adminConfigured });
    }

    // First-time setup: allows ONLY an Admin account to set the initial password
    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    [HttpPost("first-time-setup")]
    public async Task<IActionResult> FirstTimeSetup(
        [FromBody] FirstTimeSetupRequest request,
        CancellationToken ct)
    {
        var adminConfigured = await db.Users.AnyAsync(
            u => u.Role == UserRole.Admin && !string.IsNullOrEmpty(u.PasswordHash),
            ct);

        if (adminConfigured)
        {
            return StatusCode(StatusCodes.Status403Forbidden,
                "Initial admin setup has already been completed.");
        }

        if (string.IsNullOrWhiteSpace(request.Email) ||
            string.IsNullOrWhiteSpace(request.Password))
        {
            return BadRequest("Email and password are required.");
        }

        var email = request.Email.Trim();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);

        if (user == null || user.Role != UserRole.Admin)
        {
            return Unauthorized("Only a valid Admin email can complete first-time setup.");
        }

        user.PasswordHash = passwordHasher.HashPassword(user, request.Password);
        await db.SaveChangesAsync(ct);

        var claims = new List<Claim>
    {
        new(ClaimTypes.NameIdentifier, user.Id.ToString()),
        new(ClaimTypes.Name, user.Name),
        new(ClaimTypes.Email, user.Email),
        new(ClaimTypes.Role, user.Role.ToString())
    };

        var identity = new ClaimsIdentity(
            claims,
            CookieAuthenticationDefaults.AuthenticationScheme);

        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity));

        return Ok(new LoginResponse(
            user.Id,
            user.Name,
            user.Email,
            user.Role.ToString()));
    }

    // Allow a logged-in Admin to set or reset any user's password
    [Authorize(Roles = "Admin")]
    [IgnoreAntiforgeryToken]
    [HttpPost("admin/set-password")]
    public async Task<IActionResult> AdminSetPassword(
        [FromBody] AdminSetPasswordRequest request,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.NewPassword))
        {
            return BadRequest("A new password is required.");
        }

        var targetUser = await db.Users.FirstOrDefaultAsync(u => u.Id == request.UserId, ct);
        if (targetUser == null)
        {
            return NotFound("User not found.");
        }

        targetUser.PasswordHash = passwordHasher.HashPassword(targetUser, request.NewPassword);
        await db.SaveChangesAsync(ct);

        return Ok(new { message = $"Password updated for {targetUser.Name}." });
    }

    public sealed record FirstTimeSetupRequest(string Email, string Password);
    public sealed record AdminSetPasswordRequest(int UserId, string NewPassword);

    // Log in using email and password
    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    [HttpPost("login")]
    public async Task<IActionResult> Login(
        [FromBody] LoginRequest request,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Email) ||
            string.IsNullOrWhiteSpace(request.Password))
        {
            return BadRequest("Email and password are required.");
        }

        var email = request.Email.Trim();

        var user = await db.Users
            .FirstOrDefaultAsync(u => u.Email == email, ct);

        if (user == null || string.IsNullOrEmpty(user.PasswordHash))
        {
            return Unauthorized("Invalid email or password.");
        }

        var result = passwordHasher.VerifyHashedPassword(
            user, user.PasswordHash, request.Password);

        if (result == PasswordVerificationResult.Failed)
        {
            return Unauthorized("Invalid email or password.");
        }

        var claims = new List<Claim>
    {
        new(ClaimTypes.NameIdentifier, user.Id.ToString()),
        new(ClaimTypes.Name, user.Name),
        new(ClaimTypes.Email, user.Email),
        new(ClaimTypes.Role, user.Role.ToString())
    };

        var identity = new ClaimsIdentity(
            claims,
            CookieAuthenticationDefaults.AuthenticationScheme
        );

        var principal = new ClaimsPrincipal(identity);

        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            principal
        );

        return Ok(new LoginResponse(
            user.Id,
            user.Name,
            user.Email,
            user.Role.ToString()
        ));
    }

    // Log out the currently authenticated user
    [Authorize]
    [HttpPost("logout")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(
            CookieAuthenticationDefaults.AuthenticationScheme
        );

        return Ok(new { message = "Logged out successfully." });
    }

    // Return information about the logged-in user
    [Authorize]
    [HttpGet("me")]
    public IActionResult GetCurrentUser()
    {
        return Ok(new
        {
            UserId = User.FindFirstValue(ClaimTypes.NameIdentifier),
            Name = User.Identity?.Name,
            Email = User.FindFirstValue(ClaimTypes.Email),
            Role = User.FindFirstValue(ClaimTypes.Role)
        });
    }

    // Issue a CSRF token for authenticated requests
    [Authorize]
    [HttpGet("csrf-token")]
    public IActionResult GetCsrfToken()
    {
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);

        Response.Headers.CacheControl = "no-store";

        return Ok(new
        {
            token = tokens.RequestToken
        });
    }
}

