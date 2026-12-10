using HorizonLunaris.Api.Services;
using HorizonLunaris.Contracts;
using HorizonLunaris.Domain.Entities;
using HorizonLunaris.Domain.Enums;
using HorizonLunaris.Tests.Support;

namespace HorizonLunaris.Tests;

public class ProjectTaskServiceTests
{
    [Fact]
    public async Task Admin_CanDeleteProjectAndItsTasks()
    {
        using var testDb = new TestDb();
        var admin = testDb.Context.Users.Single(user => user.Role == UserRole.Admin);
        var project = new Project
        {
            Name = "Temporary Project",
            CreatedById = admin.Id,
            CreatedAtUtc = DateTime.UtcNow
        };
        testDb.Context.Projects.Add(project);
        await testDb.Context.SaveChangesAsync();

        testDb.Context.Tasks.Add(new TaskItem
        {
            Title = "Temporary Task",
            ProjectId = project.Id,
            CreatedAtUtc = DateTime.UtcNow
        });
        await testDb.Context.SaveChangesAsync();

        var service = new ProjectTaskService(testDb.Context, new FakeCurrentUser(admin));
        await service.DeleteProjectAsync(project.Id);

        Assert.False(testDb.Context.Projects.Any(candidate => candidate.Id == project.Id));
        Assert.False(testDb.Context.Tasks.Any(candidate => candidate.ProjectId == project.Id));
    }

    [Fact]
    public async Task ProjectManager_CannotDeleteProject()
    {
        using var testDb = new TestDb();
        var manager = testDb.Context.Users.Single(user => user.Role == UserRole.ProjectManager);
        var project = new Project
        {
            Name = "Protected Project",
            CreatedById = manager.Id,
            CreatedAtUtc = DateTime.UtcNow
        };
        testDb.Context.Projects.Add(project);
        await testDb.Context.SaveChangesAsync();

        var service = new ProjectTaskService(testDb.Context, new FakeCurrentUser(manager));

        await Assert.ThrowsAsync<ForbiddenException>(() => service.DeleteProjectAsync(project.Id));
        Assert.True(testDb.Context.Projects.Any(candidate => candidate.Id == project.Id));
    }

    [Fact]
    public async Task DeleteProject_UnknownProject_IsNotFound()
    {
        using var testDb = new TestDb();
        var admin = testDb.Context.Users.Single(user => user.Role == UserRole.Admin);
        var service = new ProjectTaskService(testDb.Context, new FakeCurrentUser(admin));

        await Assert.ThrowsAsync<NotFoundException>(() => service.DeleteProjectAsync(-1));
    }

    private sealed class FakeCurrentUser(User user) : ICurrentUser
    {
        public Task<User> GetRequiredAsync(CancellationToken ct = default) => Task.FromResult(user);

        public Task<User> GetRequiredProjectManagerAsync(CancellationToken ct = default) =>
            user.Role is UserRole.ProjectManager or UserRole.Admin
                ? Task.FromResult(user)
                : Task.FromException<User>(new ForbiddenException("Only a Project Manager or Admin can perform this action."));

        public Task<User> GetRequiredAdminAsync(CancellationToken ct = default) =>
            user.Role == UserRole.Admin
                ? Task.FromResult(user)
                : Task.FromException<User>(new ForbiddenException("Only an Admin can manage users."));
    }
}
