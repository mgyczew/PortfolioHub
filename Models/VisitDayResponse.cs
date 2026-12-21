namespace PortfolioHub.Models;

/// <summary>Aggregated portfolio visits for one calendar day.</summary>
public sealed record VisitDayResponse(DateOnly Date, int Visits, int UniqueVisitors);
