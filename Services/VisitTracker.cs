using PortfolioHub.Models;

namespace PortfolioHub.Services;

public sealed class VisitTracker
{
    private readonly object _sync = new();
    private readonly HashSet<string> _uniqueVisitors = new(StringComparer.Ordinal);
    private readonly SortedDictionary<DateOnly, DailyVisitStats> _daily = new();
    private int _totalVisits;

    public void RecordVisit(string visitorId)
    {
        lock (_sync)
        {
            _totalVisits++;
            _uniqueVisitors.Add(visitorId);

            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            if (!_daily.TryGetValue(today, out var stats))
            {
                stats = new DailyVisitStats();
                _daily[today] = stats;
            }

            stats.Visits++;
            stats.UniqueVisitors.Add(visitorId);
        }
    }

    public VisitStatisticsResponse GetStatistics()
    {
        lock (_sync)
        {
            var days = _daily
                .OrderByDescending(entry => entry.Key)
                .Take(365)
                .Select(entry => new VisitDayResponse(
                    entry.Key,
                    entry.Value.Visits,
                    entry.Value.UniqueVisitors.Count))
                .ToArray();

            return new VisitStatisticsResponse(_totalVisits, _uniqueVisitors.Count, days);
        }
    }

    private sealed class DailyVisitStats
    {
        public int Visits { get; set; }
        public HashSet<string> UniqueVisitors { get; } = new(StringComparer.Ordinal);
    }
}
