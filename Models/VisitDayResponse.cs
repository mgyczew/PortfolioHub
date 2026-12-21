namespace PortfolioHub.Models;

/// <summary>Aggregated portfolio visits for one calendar day.</summary>
public sealed record VisitDayResponse(DateOnly Date, long Visits, long UniqueVisitors);
