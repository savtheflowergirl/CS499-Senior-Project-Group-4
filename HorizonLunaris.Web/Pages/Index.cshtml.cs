using HorizonLunaris.Contracts;
using HorizonLunaris.Web.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;
using System.Security.Claims;

namespace HorizonLunaris.Web.Pages;

public class IndexModel(IHorizonApiClient api) : PageModel
{
    public IReadOnlyList<UpcomingTask> UpcomingTasks { get; private set; } = [];
    public string? LoadError { get; private set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        var userIdValue = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!int.TryParse(userIdValue, out var userId))
        {
            LoadError = "Unable to identify the signed-in user.";
            return;
        }

        try
        {
            var projects = await api.GetProjectsAsync(ct);
            var upcoming = new List<UpcomingTask>();

            foreach (var project in projects)
            {
                var tasks = await api.GetTasksAsync(project.Id, ct);
                upcoming.AddRange(tasks
                    .Where(task => task.DueDateUtc.HasValue &&
                                   task.Status != HorizonLunaris.Domain.Enums.TaskItemStatus.Completed &&
                                   task.Assignees.Any(assignee => assignee.Id == userId))
                    .Select(task => new UpcomingTask(project.Name, task)));
            }

            UpcomingTasks = upcoming
                .OrderBy(item => item.Task.DueDateUtc)
                .ThenBy(item => item.ProjectName)
                .ThenBy(item => item.Task.Title)
                .ToList();
        }
        catch (Exception ex) when (ex is ApiException or HttpRequestException)
        {
            LoadError = $"Could not load your upcoming tasks: {ex.Message}";
        }
    }

    public sealed record UpcomingTask(string ProjectName, TaskDto Task);
}
