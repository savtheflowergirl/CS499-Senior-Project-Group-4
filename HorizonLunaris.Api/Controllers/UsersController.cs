using HorizonLunaris.Api.Services;
using HorizonLunaris.Contracts;
using HorizonLunaris.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HorizonLunaris.Api.Controllers;

/// <summary>Lists users for the prototype identity picker and provides Admin-only user management.</summary>
[ApiController]
[Route("api/users")]
public class UsersController(HorizonLunarisDbContext db, IUserManagementService userManagement) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] string? search, CancellationToken ct)
    {
        var query = db.Users.AsNoTracking();

        // Apply search filter if the user typed something in the search bar
        if (!string.IsNullOrWhiteSpace(search))
        {
            var lowerSearch = search.ToLower();
            query = query.Where(u =>
                u.Name.ToLower().Contains(lowerSearch) ||
                u.Email.ToLower().Contains(lowerSearch));
        }

        // You might want to order by Role then Name instead of Id for the UI
        var users = await query
            .OrderBy(u => u.Role)
            .ThenBy(u => u.Name)
            .ToListAsync(ct);

        return Ok(users.Select(u => u.ToDto()).ToList());
    }

    [HttpPost]
    public async Task<IActionResult> Create(CreateUserRequest request, CancellationToken ct) =>
        Ok(await userManagement.CreateAsync(request, ct));

    [HttpPut("{userId:int}/email")]
    public async Task<IActionResult> UpdateEmail(int userId, UpdateUserEmailRequest request, CancellationToken ct) =>
        Ok(await userManagement.UpdateEmailAsync(userId, request, ct));
}
