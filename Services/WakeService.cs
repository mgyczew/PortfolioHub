using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using PortfolioHub.Models;

namespace PortfolioHub.Services;

public sealed class WakeService(
    IProjectsService projectsService,
    IHttpClientFactory httpClientFactory,
    IConfiguration configuration,
    ILogger<WakeService> logger) : IWakeService
{
    private readonly ConcurrentDictionary<string, ProjectStatusResponse> _statuses = new(StringComparer.OrdinalIgnoreCase);

    public int WakeAll()
    {
        var projects = projectsService.GetEnabledProjects();
        foreach (var project in projects)
            WakeProject(project);
        return projects.Count;
    }

    public bool Wake(string id)
    {
        var project = projectsService.GetEnabledProject(id);
        if (project is null)
            return false;

        WakeProject(project);
        return true;
    }

    public IReadOnlyList<ProjectStatusResponse> GetStatuses() =>
        projectsService.GetEnabledProjects()
            .Select(project => _statuses.TryGetValue(project.Id, out var status)
                ? status
                : new ProjectStatusResponse(project.Id, "sleeping", null, null))
            .ToArray();

    private void WakeProject(ProjectDefinition project)
    {
        while (true)
        {
            var current = _statuses.GetOrAdd(project.Id,
                id => new ProjectStatusResponse(id, "sleeping", null, null));
            if (current.Status == "waking")
                return;

            var waking = current with { Status = "waking" };
            if (!_statuses.TryUpdate(project.Id, waking, current))
                continue;

            _ = CheckProjectAsync(project);
            return;
        }
    }

    private async Task CheckProjectAsync(ProjectDefinition project)
    {
        var stopwatch = Stopwatch.StartNew();
        try
        {
            var username = configuration[$"Wake:Credentials:{project.Id}:Username"];
            var password = configuration[$"Wake:Credentials:{project.Id}:Password"];

            if (project.AuthType is not null &&
                (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password)))
            {
                stopwatch.Stop();
                _statuses[project.Id] = new ProjectStatusResponse(
                    project.Id, "login_required", DateTimeOffset.UtcNow, stopwatch.ElapsedMilliseconds);
                logger.LogInformation("Project {ProjectId} requires login credentials", project.Id);
                return;
            }

            using var response = await WakeProjectRequestAsync(project, username, password);
            stopwatch.Stop();
            var status = response.IsSuccessStatusCode ? "up" : "error";
            _statuses[project.Id] = new ProjectStatusResponse(
                project.Id, status, DateTimeOffset.UtcNow, stopwatch.ElapsedMilliseconds);

            if (response.IsSuccessStatusCode)
                logger.LogInformation("Project {ProjectId} responded with {StatusCode} in {ElapsedMs} ms",
                    project.Id, (int)response.StatusCode, stopwatch.ElapsedMilliseconds);
            else
                logger.LogWarning("Project {ProjectId} responded with {StatusCode} in {ElapsedMs} ms",
                    project.Id, (int)response.StatusCode, stopwatch.ElapsedMilliseconds);
        }
        catch (OperationCanceledException exception)
        {
            stopwatch.Stop();
            _statuses[project.Id] = new ProjectStatusResponse(
                project.Id, "error", DateTimeOffset.UtcNow, stopwatch.ElapsedMilliseconds);
            logger.LogWarning(exception, "Wake request timed out for project {ProjectId}", project.Id);
        }
        catch (HttpRequestException exception)
        {
            stopwatch.Stop();
            _statuses[project.Id] = new ProjectStatusResponse(
                project.Id, "error", DateTimeOffset.UtcNow, stopwatch.ElapsedMilliseconds);
            logger.LogWarning(exception, "Wake request failed for project {ProjectId}", project.Id);
        }
        catch (Exception exception)
        {
            stopwatch.Stop();
            _statuses[project.Id] = new ProjectStatusResponse(
                project.Id, "error", DateTimeOffset.UtcNow, stopwatch.ElapsedMilliseconds);
            logger.LogError(exception, "Unexpected error while waking project {ProjectId}", project.Id);
        }
    }

    private async Task<HttpResponseMessage> WakeProjectRequestAsync(
        ProjectDefinition project,
        string? username,
        string? password)
    {
        var client = httpClientFactory.CreateClient("ProjectWake");

        if (!string.IsNullOrWhiteSpace(project.WakeUrl))
        {
            var wakeResponse = await client.GetAsync(
                project.WakeUrl,
                HttpCompletionOption.ResponseHeadersRead);
            if (!wakeResponse.IsSuccessStatusCode)
                return wakeResponse;

            wakeResponse.Dispose();
        }

        if (string.Equals(project.AuthType, "form", StringComparison.OrdinalIgnoreCase))
        {
            var baseUri = new Uri(project.Url);
            var loginUri = new Uri(baseUri, project.LoginUrl ?? "/login");
            var loginFieldName = project.LoginFieldName ?? "username";
            var credentials = new Dictionary<string, string>
            {
                [loginFieldName] = username!,
                ["password"] = password!
            };

            using var loginResponse = await client.PostAsJsonAsync(loginUri, credentials);
            if (!loginResponse.IsSuccessStatusCode)
                return loginResponse;

            using var rootResponse = await client.GetAsync(project.Url,
                HttpCompletionOption.ResponseHeadersRead);
            return rootResponse;
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, project.Url);
        if (string.Equals(project.AuthType, "basic", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(username) && !string.IsNullOrWhiteSpace(password))
        {
            var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{username}:{password}"));
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", encoded);
        }

        return await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
    }
}
