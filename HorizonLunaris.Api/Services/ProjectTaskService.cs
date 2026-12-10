using HorizonLunaris.Contracts;
using HorizonLunaris.Data;
using HorizonLunaris.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace HorizonLunaris.Api.Services;

// FEATURE 1 OWNER: replace each NotImplementedException with a real implementation.
// Suggested rules: only a Project Manager creates projects/tasks and assigns owners;
// a parent task must belong to the same project; the owner must exist.
public class ProjectTaskService(HorizonLunarisDbContext db, ICurrentUser currentUser) : IProjectTaskService
{
    public async Task<ProjectDto> CreateProjectAsync(
        CreateProjectRequest request,
        CancellationToken ct = default)
    {
        var user = await currentUser.GetRequiredProjectManagerAsync(ct);

        if (string.IsNullOrWhiteSpace(request.Name))
        {
            throw new BusinessRuleException("Project name cannot be null.");
        }

        var project = new Project
        {
            Name = request.Name.Trim(),
            Description = request.Description,
            CreatedById = user.Id,
            CreatedAtUtc = DateTime.UtcNow
        };

        db.Projects.Add(project);
        await db.SaveChangesAsync(ct);

        return project.ToDto();
    }

    public async Task<IReadOnlyList<ProjectDto>> GetProjectsAsync(CancellationToken ct = default)
    {
        var projects = await db.Projects
            .OrderBy(p => p.Id)
            .ToListAsync(ct);

        return projects.Select(p => p.ToDto()).ToList();
    }

    public async Task<ProjectDto> GetProjectAsync(int projectId, CancellationToken ct = default)
    {
        var project = await db.Projects.FindAsync(new object[] { projectId }, ct);

        if (project == null)
        {
            throw new NotFoundException("Project not found.");
        }

        return project.ToDto();
    }

    public async Task DeleteProjectAsync(int projectId, CancellationToken ct = default)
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

            foreach (var task in tasks)
            {
                task.ParentTaskId = null;
            }

            await db.SaveChangesAsync(ct);

            var comments = await db.Comments
                .Where(comment => taskIds.Contains(comment.TaskItemId))
                .ToListAsync(ct);
            db.Comments.RemoveRange(comments);

            await db.SaveChangesAsync(ct);
            db.Tasks.RemoveRange(tasks);
            await db.SaveChangesAsync(ct);
        }

        db.Projects.Remove(project);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task<TaskDto> CreateTaskAsync(int projectId, CreateTaskRequest request, CancellationToken ct = default)
    {
        await currentUser.GetRequiredProjectManagerAsync(ct);

        var project = await db.Projects.FindAsync(new object[] { projectId }, ct);
        if (project == null)
        {
            throw new NotFoundException("Project not found.");
        }

        if (string.IsNullOrWhiteSpace(request.Title))
        {
            throw new BusinessRuleException("Task title cannot be null.");
        }

        if (request.ParentTaskId.HasValue)
        {
            var parentTask = await db.Tasks.FindAsync(new object[] { request.ParentTaskId.Value }, ct);
            if (parentTask == null || parentTask.ProjectId != projectId)
            {
                throw new BusinessRuleException("Parent task must be initiated to this project.");
            }
        }

        var requestedAssigneeIds = (request.AssigneeIds ?? [])
            .Concat(request.OwnerId.HasValue ? [request.OwnerId.Value] : [])
            .Distinct()
            .ToArray();

        var assignees = await db.Users
            .Where(user => requestedAssigneeIds.Contains(user.Id))
            .ToListAsync(ct);

        if (assignees.Count != requestedAssigneeIds.Length)
        {
            throw new NotFoundException("One or more assigned users were not found.");
        }

        var task = new TaskItem
        {
            Title = request.Title.Trim(),
            Description = request.Description,
            DueDateUtc = request.DueDateUtc,
            ProjectId = projectId,
            ParentTaskId = request.ParentTaskId,
            Assignees = assignees,
            CreatedAtUtc = DateTime.UtcNow
        };

        db.Tasks.Add(task);
        await db.SaveChangesAsync(ct);

        return task.ToDto();
    }

    public async Task<IReadOnlyList<TaskDto>> GetTasksAsync(int projectId, CancellationToken ct = default)
    {
        var project = await db.Projects.FindAsync(new object[] { projectId }, ct);
        if (project == null)
        {
            throw new NotFoundException("Project not found.");
        }

        var tasks = await db.Tasks
            .Where(t => t.ProjectId == projectId)
            .Include(t => t.Assignees)
            .Include(t => t.Prerequisites)
            .OrderBy(t => t.Id)
            .ToListAsync(ct);

        return tasks.Select(t => t.ToDto()).ToList();
    }

    public async Task<TaskDto> GetTaskAsync(int taskId, CancellationToken ct = default)
    {
        var task = await db.Tasks
            .Include(t => t.Assignees)
            .Include(t => t.Prerequisites)
            .FirstOrDefaultAsync(t => t.Id == taskId, ct);

        if (task == null)
        {
            throw new NotFoundException("Task not found.");
        }

        return task.ToDto();
    }

    public Task<TaskDto> AssignOwnerAsync(int taskId, AssignOwnerRequest request, CancellationToken ct = default) =>
        AssignAssigneesAsync(taskId, new AssignAssigneesRequest([request.OwnerId]), ct);

    public async Task<TaskDto> AssignAssigneesAsync(
        int taskId, AssignAssigneesRequest request, CancellationToken ct = default)
    {
        await currentUser.GetRequiredProjectManagerAsync(ct);

        var task = await db.Tasks
            .Include(t => t.Assignees)
            .Include(t => t.Prerequisites)
            .FirstOrDefaultAsync(t => t.Id == taskId, ct);

        if (task is null)
        {
            throw new NotFoundException("Task not found.");
        }

        var requestedIds = request.AssigneeIds.Distinct().ToArray();
        var assignees = await db.Users
            .Where(user => requestedIds.Contains(user.Id))
            .ToListAsync(ct);

        if (assignees.Count != requestedIds.Length)
        {
            throw new NotFoundException("One or more assigned users were not found.");
        }

        task.Assignees.Clear();
        foreach (var assignee in assignees)
        {
            task.Assignees.Add(assignee);
        }

        await db.SaveChangesAsync(ct);
        return task.ToDto();
    }

    public async Task<TaskDto> UpdateTaskAsync(
        int taskId,
        UpdateTaskRequest request,
        CancellationToken ct = default)
    {
        await currentUser.GetRequiredProjectManagerAsync(ct);

        var task = await db.Tasks
            .Include(t => t.Assignees)
            .Include(t => t.Prerequisites)
            .FirstOrDefaultAsync(t => t.Id == taskId, ct);

        if (task == null)
        {
            throw new NotFoundException("Task not found.");
        }

        if (string.IsNullOrWhiteSpace(request.Title))
        {
            throw new BusinessRuleException("Task title cannot be empty.");
        }

        if (request.Title.Trim().Length > 200)
        {
            throw new BusinessRuleException("Task title is too long.");
        }

        if (request.Description?.Length > 4000)
        {
            throw new BusinessRuleException("Task description is too long.");
        }

        task.Title = request.Title.Trim();
        task.Description = request.Description;
        task.DueDateUtc = request.DueDateUtc;

        await db.SaveChangesAsync(ct);

        return task.ToDto();
    }

    public async Task DeleteTaskAsync(
        int taskId,
        DeleteTaskRequest request,
        CancellationToken ct = default)
    {
        await currentUser.GetRequiredProjectManagerAsync(ct);

        var task = await db.Tasks
            .FirstOrDefaultAsync(t => t.Id == taskId, ct);

        if (task == null)
        {
            throw new NotFoundException("Task not found.");
        }

        if (!Enum.IsDefined(request.Mode))
        {
            throw new BusinessRuleException("Invalid deletion option.");
        }

        var projectTasks = await db.Tasks
            .Where(t => t.ProjectId == task.ProjectId)
            .ToListAsync(ct);

        var children = projectTasks
            .Where(t => t.ParentTaskId == taskId)
            .ToList();

        if (request.Mode == TaskDeletionMode.TaskOnly && children.Count > 0)
        {
            throw new BusinessRuleException("This task has subtasks. Choose a chain deletion option.");
        }

        var tasksToDelete = new List<TaskItem> { task };

        if (request.Mode == TaskDeletionMode.DeleteChildren)
        {
            var queue = new Queue<int>();
            var visited = new HashSet<int> { taskId };
            queue.Enqueue(taskId);

            while (queue.Count > 0)
            {
                var parentId = queue.Dequeue();

                foreach (var child in projectTasks.Where(t => t.ParentTaskId == parentId))
                {
                    if (visited.Add(child.Id))
                    {
                        tasksToDelete.Add(child);
                        queue.Enqueue(child.Id);
                    }
                }
            }
        }

        var deletedIds = tasksToDelete.Select(t => t.Id).ToHashSet();

        var hasExternalDependencies = await db.TaskDependencies.AnyAsync(
            d =>
                (deletedIds.Contains(d.DependentTaskId) && !deletedIds.Contains(d.PrerequisiteTaskId)) ||
                (deletedIds.Contains(d.PrerequisiteTaskId) && !deletedIds.Contains(d.DependentTaskId)),
            ct);

        if (hasExternalDependencies)
        {
            throw new BusinessRuleException("Cannot delete tasks with dependencies outside the deletion group.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        var internalDependencies = await db.TaskDependencies
            .Where(d => deletedIds.Contains(d.DependentTaskId) && deletedIds.Contains(d.PrerequisiteTaskId))
            .ToListAsync(ct);
        db.TaskDependencies.RemoveRange(internalDependencies);
        await db.SaveChangesAsync(ct);

        if (request.Mode == TaskDeletionMode.KeepChildren)
        {
            foreach (var child in children)
            {
                child.ParentTaskId = task.ParentTaskId;
            }

            await db.SaveChangesAsync(ct);
        }

        if (request.Mode == TaskDeletionMode.DeleteChildren)
        {
            var remaining = tasksToDelete.ToDictionary(t => t.Id);

            while (remaining.Count > 0)
            {
                var leafTasks = remaining.Values
                    .Where(t => !remaining.Values.Any(child => child.ParentTaskId == t.Id))
                    .ToList();

                if (leafTasks.Count == 0)
                {
                    throw new BusinessRuleException("Invalid task hierarchy detected.");
                }

                var leafIds = leafTasks.Select(t => t.Id).ToArray();
                var comments = await db.Comments
                    .Where(comment => leafIds.Contains(comment.TaskItemId))
                    .ToListAsync(ct);
                db.Comments.RemoveRange(comments);
                db.Tasks.RemoveRange(leafTasks);
                await db.SaveChangesAsync(ct);

                foreach (var leaf in leafTasks)
                {
                    remaining.Remove(leaf.Id);
                }
            }
        }
        else
        {
            var comments = await db.Comments
                .Where(comment => comment.TaskItemId == task.Id)
                .ToListAsync(ct);
            db.Comments.RemoveRange(comments);
            db.Tasks.Remove(task);
            await db.SaveChangesAsync(ct);
        }

        await transaction.CommitAsync(ct);
    }
}
