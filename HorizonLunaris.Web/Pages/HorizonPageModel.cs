using HorizonLunaris.Contracts;
using HorizonLunaris.Domain.Enums;
using HorizonLunaris.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using System.Security.Claims;

namespace HorizonLunaris.Web.Pages;

/// <summary>
/// Base class for pages that call the API. Knows who is "acting" (from the sidebar picker / session)
/// and carries one-shot success and error messages across redirects.
/// </summary>
public abstract class HorizonPageModel(IHorizonApiClient api) : PageModel
{
    protected IHorizonApiClient Api { get; } = api;

    public IReadOnlyList<UserDto> Users { get; private set; } = [];
    public UserDto? CurrentUser { get; private set; }
    public bool IsProjectManager => CurrentUser?.Role is UserRole.ProjectManager or UserRole.Admin;
    public bool IsAdmin => CurrentUser?.Role == UserRole.Admin;

    // Shown once after a POST -> redirect
    [TempData] public string? Message { get; set; }
    [TempData] public string? ErrorMessage { get; set; }

    /// <summary>Display text for a status ("InProgress" -> "In Progress").</summary>
    public string Label(TaskItemStatus status) =>
        status == TaskItemStatus.InProgress ? "In Progress" : status.ToString();

    protected async Task LoadUsersAsync(CancellationToken ct)
    {
        Users = await api.GetUsersAsync(null, ct);
        var idValue = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

        CurrentUser = int.TryParse(idValue, out var id)
            ? Users.FirstOrDefault(u => u.Id == id)
            : null;
    }
}
