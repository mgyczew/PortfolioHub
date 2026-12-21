using PortfolioHub.Models;

namespace PortfolioHub.Services;

public interface IProjectsService
{
    IReadOnlyList<ProjectDefinition> GetEnabledProjects();
    ProjectDefinition? GetEnabledProject(string id);
}
