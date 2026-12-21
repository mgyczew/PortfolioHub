namespace PortfolioHub.Models;

/// <summary>Project details visible to portfolio visitors.</summary>
public sealed record ProjectResponse(
    string Id,
    string Name,
    string Description,
    IReadOnlyList<string> Tech,
    string Url,
    string? RepoUrl,
    string? Screenshot,
    string OpenUrl,
    bool LoginRequired);
