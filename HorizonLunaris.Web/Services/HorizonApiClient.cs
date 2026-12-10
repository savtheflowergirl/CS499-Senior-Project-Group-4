
using System.Net.Http.Json;
using System.Text.Json;
using HorizonLunaris.Contracts;

namespace HorizonLunaris.Web.Services;

public class HorizonApiClient(HttpClient http) : IHorizonApiClient
{
    private static readonly JsonSerializerOptions Json = ContractJson.Options;

    // ----- Users -----
    public Task<IReadOnlyList<UserDto>> GetUsersAsync(string? search = null, CancellationToken ct = default)
    {
        var url = string.IsNullOrWhiteSpace(search)
            ? "api/users"
            : $"api/users?search={Uri.EscapeDataString(search)}";

        return SendAsync<IReadOnlyList<UserDto>>(HttpMethod.Get, url, null, ct);
    }

    public async Task SetUserPasswordAsync(int userId, string newPassword, CancellationToken ct = default)
    {
        using var response = await http.PostAsJsonAsync(
            "api/auth/admin/set-password",
            new { userId, newPassword },
            Json,
            ct);

        await EnsureSuccessAsync(response, ct);
    }

    public Task<UserDto> CreateUserAsync(CreateUserRequest request, CancellationToken ct = default) =>
        SendAsync<UserDto>(HttpMethod.Post, "api/users", request, ct);

    public Task<UserDto> UpdateUserEmailAsync(int userId, UpdateUserEmailRequest request, CancellationToken ct = default) =>
        SendAsync<UserDto>(HttpMethod.Put, $"api/users/{userId}/email", request, ct);

    // ----- Feature 1 -----
    public Task<IReadOnlyList<ProjectDto>> GetProjectsAsync(CancellationToken ct = default) =>
        SendAsync<IReadOnlyList<ProjectDto>>(HttpMethod.Get, "api/projects", null, ct);

    public Task<ProjectDto> GetProjectAsync(int projectId, CancellationToken ct = default) =>
        SendAsync<ProjectDto>(HttpMethod.Get, $"api/projects/{projectId}", null, ct);

    public Task<ProjectDto> CreateProjectAsync(CreateProjectRequest request, CancellationToken ct = default) =>
        SendAsync<ProjectDto>(HttpMethod.Post, "api/projects", request, ct);

    public Task<IReadOnlyList<TaskDto>> GetTasksAsync(int projectId, CancellationToken ct = default) =>
        SendAsync<IReadOnlyList<TaskDto>>(HttpMethod.Get, $"api/projects/{projectId}/tasks", null, ct);

    public Task<TaskDto> CreateTaskAsync(int projectId, CreateTaskRequest request, CancellationToken ct = default) =>
        SendAsync<TaskDto>(HttpMethod.Post, $"api/projects/{projectId}/tasks", request, ct);

    public Task<TaskDto> GetTaskAsync(int taskId, CancellationToken ct = default) =>
        SendAsync<TaskDto>(HttpMethod.Get, $"api/tasks/{taskId}", null, ct);

    public Task<TaskDto> AssignOwnerAsync(int taskId, AssignOwnerRequest request, CancellationToken ct = default) =>
        SendAsync<TaskDto>(HttpMethod.Put, $"api/tasks/{taskId}/owner", request, ct);

    public Task<TaskDto> UpdateTaskAsync(
        int taskId,
        UpdateTaskRequest request,
        CancellationToken ct = default) =>
        SendAsync<TaskDto>(
            HttpMethod.Put,
            $"api/tasks/{taskId}",
            request,
            ct);

    // Delete task; SM
    // Delete a task using the selected deletion mode; SM
    public async Task DeleteTaskAsync(
        int taskId,
        DeleteTaskRequest request,
        CancellationToken ct = default)
    {
        using var message = new HttpRequestMessage(
            HttpMethod.Delete,
            $"api/tasks/{taskId}");

        message.Content = JsonContent.Create(
            request,
            options: Json);

        using var response = await http.SendAsync(message, ct);
        await EnsureSuccessAsync(response, ct);
    }
    public Task<TaskDto> AssignAssigneesAsync(int taskId, AssignAssigneesRequest request, CancellationToken ct = default) =>
        SendAsync<TaskDto>(HttpMethod.Put, $"api/tasks/{taskId}/assignees", request, ct);

    // ----- Feature 2 -----
    public Task<StatusUpdateResult> UpdateStatusAsync(int taskId, UpdateStatusRequest request, CancellationToken ct = default) =>
        SendAsync<StatusUpdateResult>(HttpMethod.Put, $"api/tasks/{taskId}/status", request, ct);

    public Task<IReadOnlyList<CommentDto>> GetCommentsAsync(int taskId, CancellationToken ct = default) =>
        SendAsync<IReadOnlyList<CommentDto>>(HttpMethod.Get, $"api/tasks/{taskId}/comments", null, ct);

    public Task<CommentDto> AddCommentAsync(int taskId, AddCommentRequest request, CancellationToken ct = default) =>
        SendAsync<CommentDto>(HttpMethod.Post, $"api/tasks/{taskId}/comments", request, ct);

    // ----- Feature 3 -----
    public Task<IReadOnlyList<TaskDto>> GetPrerequisitesAsync(int taskId, CancellationToken ct = default) =>
        SendAsync<IReadOnlyList<TaskDto>>(HttpMethod.Get, $"api/tasks/{taskId}/dependencies", null, ct);

    public Task<TaskDto> AddDependencyAsync(int taskId, AddDependencyRequest request, CancellationToken ct = default) =>
        SendAsync<TaskDto>(HttpMethod.Post, $"api/tasks/{taskId}/dependencies", request, ct);

    public async Task RemoveDependencyAsync(int taskId, int prerequisiteTaskId, CancellationToken ct = default)
    {
        using var response = await http.DeleteAsync($"api/tasks/{taskId}/dependencies/{prerequisiteTaskId}", ct);
        await EnsureSuccessAsync(response, ct);
    }

    // ----- Manual Review Gate; SM -----
    public Task<TaskDto> SetReviewRequirementAsync(
        int taskId,
        SetReviewRequirementRequest request,
        CancellationToken ct = default) =>
        SendAsync<TaskDto>(
            HttpMethod.Put,
            $"api/tasks/{taskId}/review-requirement",
            request,
            ct);

    public Task<TaskDto> ReviewTaskAsync(
        int taskId,
        ReviewTaskRequest request,
        CancellationToken ct = default) =>
        SendAsync<TaskDto>(
            HttpMethod.Post,
            $"api/tasks/{taskId}/review",
            request,
            ct);
    public Task<EmailSenderSettingsDto> GetEmailSenderSettingsAsync(CancellationToken ct = default) =>
        SendAsync<EmailSenderSettingsDto>(HttpMethod.Get, "api/notifications/email-settings", null, ct);

    public Task<EmailSenderSettingsDto> UpdateEmailSenderSettingsAsync(UpdateEmailSenderRequest request, CancellationToken ct = default) =>
        SendAsync<EmailSenderSettingsDto>(HttpMethod.Put, "api/notifications/email-settings", request, ct);

    // ----- helpers -----
    private async Task<T> SendAsync<T>(HttpMethod method, string url, object? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType(), options: Json);
        }

        using var response = await http.SendAsync(request, ct);
        await EnsureSuccessAsync(response, ct);

        var result = await response.Content.ReadFromJsonAsync<T>(Json, ct);
        return result ?? throw new ApiException((int)response.StatusCode, "The API returned an empty response.");
    }


    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode) return;

        var message = $"{(int)response.StatusCode} {response.ReasonPhrase}";
        var text = await response.Content.ReadAsStringAsync(ct);

        if (!string.IsNullOrWhiteSpace(text))
        {
            try
            {
                using var doc = JsonDocument.Parse(text);
                var root = doc.RootElement;

                // 1. Extract ASP.NET Core validation field errors (e.g., {"errors": {"Email": ["..."]}})
                if (root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Object)
                {
                    var fieldErrors = errors.EnumerateObject()
                        .SelectMany(prop => prop.Value.ValueKind == JsonValueKind.Array
                            ? prop.Value.EnumerateArray().Select(v => v.GetString())
                            : [prop.Value.GetString()])
                        .Where(s => !string.IsNullOrWhiteSpace(s))
                        .ToList();

                    if (fieldErrors.Count > 0)
                    {
                        message = string.Join(" ", fieldErrors);
                    }
                }
                // 2. Otherwise check "detail", then "title"
                else if (root.TryGetProperty("detail", out var detail) && detail.ValueKind == JsonValueKind.String)
                {
                    message = detail.GetString()!;
                }
                else if (root.TryGetProperty("title", out var title) && title.ValueKind == JsonValueKind.String)
                {
                    message = title.GetString()!;
                }
            }
            catch (JsonException)
            {
                // Plain-text error body from API
                message = text.Trim();
            }
        }

        throw new ApiException((int)response.StatusCode, message);
    }
}
