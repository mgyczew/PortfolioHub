using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using PortfolioHub.Services;

namespace PortfolioHub.Tests;

[TestClass]
public sealed class VisitTrackerTests
{
    [TestMethod]
    public async Task StatisticsExcludeVisitsOlderThanTheLast365CalendarDays()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"portfolio-hub-{Guid.NewGuid():N}.db");
        var tracker = new VisitTracker(
            new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Data:DatabasePath"] = databasePath
                })
                .Build(),
            new TestWebHostEnvironment(Path.GetTempPath()),
            NullLogger<VisitTracker>.Instance);

        try
        {
            await tracker.InitializeAsync();
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            await InsertVisitAsync(databasePath, today, "today");
            await InsertVisitAsync(databasePath, today.AddDays(-364), "oldest-included");
            await InsertVisitAsync(databasePath, today.AddDays(-365), "excluded");

            var statistics = await tracker.GetStatisticsAsync();

            Assert.AreEqual(2L, statistics.TotalVisits);
            Assert.AreEqual(2L, statistics.UniqueVisitors);
            CollectionAssert.AreEqual(
                new[] { today, today.AddDays(-364) },
                statistics.Days.Select(day => day.Date).ToArray());
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            File.Delete(databasePath);
            File.Delete($"{databasePath}-wal");
            File.Delete($"{databasePath}-shm");
        }
    }

    private static async Task InsertVisitAsync(string databasePath, DateOnly date, string visitorHash)
    {
        await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = databasePath
        }.ToString());
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO VisitEvents (VisitDate, VisitorIdHash) VALUES ($date, $visitorHash);";
        command.Parameters.AddWithValue("$date", date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$visitorHash", visitorHash);
        await command.ExecuteNonQueryAsync();
    }

    private sealed class TestWebHostEnvironment(string rootPath) : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "PortfolioHub.Tests";
        public string WebRootPath { get; set; } = Path.Combine(rootPath, "wwwroot");
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string EnvironmentName { get; set; } = "Testing";
        public string ContentRootPath { get; set; } = rootPath;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
