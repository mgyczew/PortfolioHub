using PortfolioHub.Models;
using PortfolioHub.Services;

namespace PortfolioHub.Endpoints;

public static class ProjectEndpoints
{
    public static void MapProjectEndpoints(this WebApplication app)
    {
        app.MapGet("/api/projects", (IProjectsService projectsService, SsoLaunchService ssoLaunchService) =>
                TypedResults.Ok(projectsService.GetEnabledProjects().Select(project =>
                    new ProjectResponse(project.Id, project.Name, project.Description, project.Tech,
                        project.Url, project.RepoUrl, project.Screenshot,
                        ssoLaunchService.GetLaunchPath(project) ?? project.Url,
                        project.SsoEndpoint is not null && !ssoLaunchService.HasCredentials(project))).ToArray()))
            .WithName("GetProjects")
            .WithSummary("List enabled portfolio projects")
            .Produces<ProjectResponse[]>(StatusCodes.Status200OK);

        app.MapPost("/api/wake", (IWakeService wakeService) =>
                TypedResults.Accepted("/api/status", new WakeRequestResponse(wakeService.WakeAll())))
            .WithName("WakeAllProjects")
            .WithSummary("Wake all enabled projects without waiting for their responses")
            .Produces<WakeRequestResponse>(StatusCodes.Status202Accepted);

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
            .Produces(StatusCodes.Status404NotFound);

        app.MapGet("/api/status", (IWakeService wakeService) =>
                TypedResults.Ok(wakeService.GetStatuses().ToArray()))
            .WithName("GetProjectStatuses")
            .WithSummary("Get current in-memory project wake statuses")
            .Produces<ProjectStatusResponse[]>(StatusCodes.Status200OK);

        app.MapGet("/launch/{id}", LaunchProject)
            .WithName("LaunchProjectWithSso")
            .WithSummary("Sign a one-time SSO ticket and POST it to a configured project endpoint")
            .Produces(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound);
    }

    private static IResult LaunchProject(
        string id,
        IProjectsService projectsService,
        SsoLaunchService ssoLaunchService,
        HttpContext context)
    {
        var project = projectsService.GetEnabledProject(id);
        var document = project is null ? null : ssoLaunchService.CreateDocument(project);
        if (document is null)
            return TypedResults.NotFound();

        context.Response.Headers["Cache-Control"] = "no-store, no-cache, max-age=0";
        context.Response.Headers["Pragma"] = "no-cache";
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        context.Response.Headers["Content-Security-Policy"] =
            $"default-src 'none'; script-src 'nonce-{document.Nonce}'; form-action {document.AllowedOrigin}; base-uri 'none'; frame-ancestors 'none'";
        return TypedResults.Content(document.Html, "text/html; charset=utf-8");
    }
}
