using System.Text.Json;
using PortfolioHub.Models;

namespace PortfolioHub.Services;

public sealed class ProjectsService : IProjectsService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly IReadOnlyList<ProjectDefinition> _projects;
    private readonly ILogger<ProjectsService> _logger;

    public ProjectsService(IWebHostEnvironment environment, ILogger<ProjectsService> logger)
    {
        _logger = logger;
        var path = Path.Combine(environment.ContentRootPath, "projects.json");
        var json = File.ReadAllText(path);
        var projects = JsonSerializer.Deserialize<List<ProjectDefinition>>(json, JsonOptions)
            ?? throw new InvalidDataException("projects.json must contain a JSON array.");

        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var project in projects)
        {
            if (string.IsNullOrWhiteSpace(project.Id) || !ids.Add(project.Id))
                throw new InvalidDataException($"Project IDs in {path} must be non-empty and unique.");
            if (string.IsNullOrWhiteSpace(project.Name) || string.IsNullOrWhiteSpace(project.Description))
                throw new InvalidDataException($"Project '{project.Id}' must have a name and description.");
            if (!Uri.TryCreate(project.Url, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
                throw new InvalidDataException($"Project '{project.Id}' must have an absolute HTTP or HTTPS URL.");
            if (!string.IsNullOrWhiteSpace(project.RepoUrl) &&
                (!Uri.TryCreate(project.RepoUrl, UriKind.Absolute, out var repoUri) ||
                 (repoUri.Scheme != Uri.UriSchemeHttp && repoUri.Scheme != Uri.UriSchemeHttps)))
                throw new InvalidDataException($"Project '{project.Id}' has an invalid repository URL.");
            if (!string.IsNullOrWhiteSpace(project.SsoEndpoint) &&
                (!Uri.TryCreate(project.SsoEndpoint, UriKind.Absolute, out var ssoUri) ||
                 ssoUri.Scheme != Uri.UriSchemeHttps))
                throw new InvalidDataException($"Project '{project.Id}' must have an absolute HTTPS SSO endpoint.");
            if (!string.IsNullOrWhiteSpace(project.WakeUrl) &&
                (!Uri.TryCreate(project.WakeUrl, UriKind.Absolute, out var wakeUri) ||
                 wakeUri.Scheme != Uri.UriSchemeHttps))
                throw new InvalidDataException($"Project '{project.Id}' must have an absolute HTTPS wake URL.");
        }

        _projects = projects;
        _logger.LogInformation("Loaded {ProjectCount} projects from {ProjectsFile}", projects.Count, path);
    }

    public IReadOnlyList<ProjectDefinition> GetEnabledProjects() =>
        _projects.Where(project => project.Enabled).ToArray();

    public ProjectDefinition? GetEnabledProject(string id) =>
        _projects.FirstOrDefault(project => project.Enabled &&
            string.Equals(project.Id, id, StringComparison.OrdinalIgnoreCase));
}
