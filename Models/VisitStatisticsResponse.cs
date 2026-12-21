namespace PortfolioHub.Models;

/// <summary>Persisted portfolio visit statistics.</summary>
public sealed record VisitStatisticsResponse(
    long TotalVisits,
    long UniqueVisitors,
    IReadOnlyList<VisitDayResponse> Days);
