using System.Collections.Concurrent;
using System.Diagnostics;
using PortfolioHub.Models;

namespace PortfolioHub.Services;

public sealed class WakeService(
    IProjectsService projectsService,
    IHttpClientFactory httpClientFactory,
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

    public IReadOnlyList<ProjectStatusResponse> GetStatuses()
    {
        var now = DateTimeOffset.UtcNow;
        return projectsService.GetEnabledProjects()
            .Select(project => _statuses.TryGetValue(project.Id, out var status)
                ? status with { Status = status.GetEffectiveStatus(now) }
                : new ProjectStatusResponse(project.Id, "sleeping", null, null))
            .ToArray();
    }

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
            using var response = await WakeProjectRequestAsync(project);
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

    private async Task<HttpResponseMessage> WakeProjectRequestAsync(ProjectDefinition project)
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

        return await client.GetAsync(project.Url, HttpCompletionOption.ResponseHeadersRead);
    }
}
