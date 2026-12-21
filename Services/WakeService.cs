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

        if (string.Equals(project.AuthType, "form", StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
                throw new InvalidOperationException($"Form credentials are not configured for project '{project.Id}'.");

            var baseUri = new Uri(project.Url);
            var loginUri = new Uri(baseUri, project.LoginUrl ?? "/login");
            return await client.PostAsJsonAsync(loginUri, new
            {
                username,
                password
            });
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
