using PortfolioHub.Models;
using PortfolioHub.Services;

namespace PortfolioHub.Endpoints;

public static class ProjectEndpoints
{
    public static void MapProjectEndpoints(this WebApplication app)
    {
        app.MapGet("/api/projects", async (
                IProjectsService projectsService,
                IGitHubRepositoryMetadataService githubMetadataService,
                SsoLaunchService ssoLaunchService,
                CancellationToken cancellationToken) =>
            {
                var projects = projectsService.GetEnabledProjects();
                var projectResponses = await Task.WhenAll(projects.Select(async project =>
                {
                    var metadata = await githubMetadataService.GetMetadataAsync(project.RepoUrl, cancellationToken);
                    var description = string.IsNullOrWhiteSpace(metadata?.Description)
                        ? project.Description
                        : metadata.Description;
                    var tech = metadata?.Languages is { Count: > 0 } languages ? languages : project.Tech;

                    return new ProjectResponse(project.Id, project.Name, description, tech,
                        project.Url, project.RepoUrl, project.Screenshot,
                        ssoLaunchService.GetLaunchPath(project) ?? project.Url);
                }));

                return TypedResults.Ok(projectResponses);
            })
            .WithName("GetProjects")
            .WithSummary("List enabled portfolio projects with GitHub repository descriptions and languages")
            .Produces<ProjectResponse[]>(StatusCodes.Status200OK);

        app.MapPost("/api/wake", (IWakeService wakeService) =>
                TypedResults.Accepted("/api/status", new WakeRequestResponse(wakeService.WakeAll())))
            .WithName("WakeAllProjects")
            .WithSummary("Wake all enabled projects without waiting for their responses")
            .Produces<WakeRequestResponse>(StatusCodes.Status202Accepted)
            .RequireRateLimiting("wake-by-ip");

        app.MapPost("/api/wake/{id}",
                Microsoft.AspNetCore.Http.HttpResults.Results<
                    Microsoft.AspNetCore.Http.HttpResults.Accepted<WakeRequestResponse>,
                    Microsoft.AspNetCore.Http.HttpResults.NotFound>
                    (string id, IWakeService wakeService) =>
                        wakeService.Wake(id)
                            ? TypedResults.Accepted("/api/status", new WakeRequestResponse(1))
                            : TypedResults.NotFound())
            .WithName("WakeProject")
            .WithSummary("Wake one enabled project by its configured ID")
            .Produces<WakeRequestResponse>(StatusCodes.Status202Accepted)
            .Produces(StatusCodes.Status404NotFound)
            .RequireRateLimiting("wake-by-ip");

        app.MapGet("/api/status", (IWakeService wakeService) =>
                TypedResults.Ok(wakeService.GetStatuses().ToArray()))
            .WithName("GetProjectStatuses")
            .WithSummary("Get current in-memory project wake statuses")
            .Produces<ProjectStatusResponse[]>(StatusCodes.Status200OK);

        app.MapGet("/launch/{id}", LaunchProject)
            .WithName("LaunchProjectWithSso")
            .WithSummary("Show the animated SSO launch page while preparing the project connection")
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound);

        app.MapPost("/launch/{id}/prepare", PrepareProjectLaunch)
            .WithName("PrepareProjectLaunch")
            .WithSummary("Wake all project components and create a one-time SSO ticket when they are ready")
            .Produces<SsoLaunchTicket>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable)
            .RequireRateLimiting("wake-by-ip");
    }

    private static IResult LaunchProject(
        string id,
        IProjectsService projectsService,
        SsoLaunchService ssoLaunchService,
        HttpContext context)
    {
        var project = projectsService.GetEnabledProject(id);
        var document = project is null ? null : ssoLaunchService.CreateLaunchPage(project);
        if (document is null)
            return TypedResults.NotFound();

        context.Response.Headers["Cache-Control"] = "no-store, no-cache, max-age=0";
        context.Response.Headers["Pragma"] = "no-cache";
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        context.Response.Headers["Content-Security-Policy"] =
            $"default-src 'none'; script-src 'self' 'nonce-{document.Nonce}'; style-src 'self' 'nonce-{document.Nonce}'; connect-src 'self'; form-action {document.AllowedFormOrigins}; base-uri 'none'; frame-ancestors 'none'";
        return TypedResults.Content(document.Html, "text/html; charset=utf-8");
    }

    private static async Task<IResult> PrepareProjectLaunch(
        string id,
        IProjectsService projectsService,
        SsoLaunchService ssoLaunchService,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var project = projectsService.GetEnabledProject(id);
        if (project is null || !ssoLaunchService.HasCredentials(project))
            return TypedResults.NotFound();

        context.Response.Headers["Cache-Control"] = "no-store, no-cache, max-age=0";
        context.Response.Headers["Pragma"] = "no-cache";
        context.Response.Headers["Referrer-Policy"] = "no-referrer";

        var ticket = await ssoLaunchService.PrepareLaunchAsync(project, cancellationToken);
        return ticket is null
            ? TypedResults.Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Nie udało się uruchomić projektu.",
                detail: "Nie wszystkie części projektu odpowiedziały sukcesem w limicie czasu. Spróbuj ponownie za chwilę.")
            : TypedResults.Ok(ticket);
    }
}
