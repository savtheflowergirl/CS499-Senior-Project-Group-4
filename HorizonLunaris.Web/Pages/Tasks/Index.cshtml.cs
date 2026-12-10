using HorizonLunaris.Contracts;
using HorizonLunaris.Web.Services;
using Microsoft.AspNetCore.Mvc;
using System.ComponentModel.DataAnnotations;

namespace HorizonLunaris.Web.Pages.Tasks;

public class IndexModel(IHorizonApiClient api) : HorizonPageModel(api)
{
    public IReadOnlyList<ProjectDto> Projects { get; private set; } = [];
    public string? LoadError { get; private set; }

    [BindProperty]
    public NewProjectInput NewProject { get; set; } = new();

    public async Task OnGetAsync(CancellationToken ct)
    {
        try
        {
            await LoadUsersAsync(ct);
            Projects = await Api.GetProjectsAsync(ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or ApiException)
        {
            LoadError = $"Could not load projects: {ex.Message}";
        }
    }

    public async Task<IActionResult> OnPostCreateProjectAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(NewProject.Name))
        {
            ErrorMessage = "Project name is required.";
            return RedirectToPage();
        }

        if (NewProject.Name.Trim().Length > 60)
        {
            ErrorMessage = "Project name cannot exceed 60 characters.";
            return RedirectToPage();
        }

        try
        {
            var description = string.IsNullOrWhiteSpace(NewProject.Description) ? null : NewProject.Description.Trim();
            var project = await Api.CreateProjectAsync(new CreateProjectRequest(NewProject.Name.Trim(), description), ct);
            Message = $"Created project \"{project.Name}\".";
            return RedirectToPage("/Tasks/Project", new { id = project.Id });
        }
        catch (Exception ex) when (ex is HttpRequestException or ApiException)
        {
            // e.g. "Only a Project Manager can perform this action."
            ErrorMessage = ex.Message;
            return RedirectToPage();
        }
    }

    public class NewProjectInput
    {
        [Required(ErrorMessage = "Project name is required.")]
        [StringLength(60, ErrorMessage = "Project name cannot exceed 60 characters.")]
        public string Name { get; set; } = "";

        [StringLength(500, ErrorMessage = "Description cannot exceed 500 characters.")]
        public string? Description { get; set; }
    }
}