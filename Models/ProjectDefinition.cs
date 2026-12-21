namespace PortfolioHub.Models;

public sealed record ProjectDefinition(
    string Id,
    string Name,
    string Description,
    IReadOnlyList<string> Tech,
    string Url,
    string? RepoUrl = null,
    string? Screenshot = null,
    bool Enabled = true,
    string? AuthType = null,
    string? LoginUrl = null,
    string? LoginFieldName = null,
    string? SsoEndpoint = null,
    string? WakeUrl = null);
