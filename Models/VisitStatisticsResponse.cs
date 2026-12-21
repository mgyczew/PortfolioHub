namespace PortfolioHub.Models;

/// <summary>In-memory portfolio visit statistics.</summary>
public sealed record VisitStatisticsResponse(
    int TotalVisits,
    int UniqueVisitors,
    IReadOnlyList<VisitDayResponse> Days);
