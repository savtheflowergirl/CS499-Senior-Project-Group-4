using HorizonLunaris.Api.Services;
using HorizonLunaris.Contracts;
using HorizonLunaris.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HorizonLunaris.Api.Controllers;

/// <summary>FEATURE 1: projects and the tasks inside them.</summary>
[ApiController]
[Route("api/projects")]
public class ProjectsController(
    IProjectTaskService service,
    HorizonLunarisDbContext db,
    ICurrentUser currentUser) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll(CancellationToken ct) => Ok(await service.GetProjectsAsync(ct));

    [HttpPost]
    public async Task<IActionResult> Create(CreateProjectRequest request, CancellationToken ct)
    {
        var project = await service.CreateProjectAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { projectId = project.Id }, project);
    }

    [HttpGet("{projectId:int}")]
    public async Task<IActionResult> Get(int projectId, CancellationToken ct) =>
        Ok(await service.GetProjectAsync(projectId, ct));

    [HttpDelete("{projectId:int}")]
    public async Task<IActionResult> Delete(int projectId, CancellationToken ct)
    {
        await currentUser.GetRequiredAdminAsync(ct);

        var project = await db.Projects
            .FirstOrDefaultAsync(candidate => candidate.Id == projectId, ct);

        if (project is null)
        {
            throw new NotFoundException("Project not found.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var tasks = await db.Tasks
            .Where(task => task.ProjectId == projectId)
            .ToListAsync(ct);
        var taskIds = tasks.Select(task => task.Id).ToArray();

        if (taskIds.Length > 0)
        {
            var dependencies = await db.TaskDependencies
                .Where(dependency =>
                    taskIds.Contains(dependency.DependentTaskId) ||
                    taskIds.Contains(dependency.PrerequisiteTaskId))
                .ToListAsync(ct);
            db.TaskDependencies.RemoveRange(dependencies);

            // Clear parent links first because the task hierarchy uses restrictive deletes.
            foreach (var task in tasks)
            {
                task.ParentTaskId = null;
            }

            await db.SaveChangesAsync(ct);
            db.Tasks.RemoveRange(tasks);
            await db.SaveChangesAsync(ct);
        }

        db.Projects.Remove(project);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return NoContent();
    }

    [HttpGet("{projectId:int}/tasks")]
    public async Task<IActionResult> GetTasks(int projectId, CancellationToken ct) =>
        Ok(await service.GetTasksAsync(projectId, ct));

    [HttpPost("{projectId:int}/tasks")]
    public async Task<IActionResult> CreateTask(int projectId, CreateTaskRequest request, CancellationToken ct)
    {
        var task = await service.CreateTaskAsync(projectId, request, ct);
        return CreatedAtAction("Get", "Tasks", new { taskId = task.Id }, task);
    }
}
