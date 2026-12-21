namespace PortfolioHub.Models;

/// <summary>Latest in-memory wake status for a project.</summary>
public sealed record ProjectStatusResponse(
    string Id,
    string Status,
    DateTimeOffset? LastCheckedAt,
    long? ResponseTimeMs);
