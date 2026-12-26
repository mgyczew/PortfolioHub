using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;
using PortfolioHub.Models;

namespace PortfolioHub.Services;

public sealed class VisitTracker
{
    private static readonly string[] BotUserAgentIndicators =
        ["bot", "crawler", "spider", "slurp", "facebookexternalhit", "headlesschrome"];

    private readonly string _connectionString;
    private readonly ILogger<VisitTracker> _logger;

    public VisitTracker(
        IConfiguration configuration,
        IWebHostEnvironment environment,
        ILogger<VisitTracker> logger)
    {
        _logger = logger;
        var configuredPath = configuration["Data:DatabasePath"];
        var databasePath = string.IsNullOrWhiteSpace(configuredPath)
            ? Path.Combine(environment.ContentRootPath, "App_Data", "portfoliohub.db")
            : Path.IsPathRooted(configuredPath)
                ? configuredPath
                : Path.Combine(environment.ContentRootPath, configuredPath);

        databasePath = Path.GetFullPath(databasePath);
        Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            DefaultTimeout = 30
        }.ToString();
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var command = connection.CreateCommand();
        command.CommandText = """
            PRAGMA journal_mode = WAL;
            CREATE TABLE IF NOT EXISTS VisitEvents (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                VisitDate TEXT NOT NULL,
                VisitorIdHash TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS IX_VisitEvents_VisitDate ON VisitEvents (VisitDate);
            CREATE INDEX IF NOT EXISTS IX_VisitEvents_VisitorIdHash ON VisitEvents (VisitorIdHash);
            """;
        await command.ExecuteNonQueryAsync(cancellationToken);
        await DeleteExpiredVisitsAsync(connection, cancellationToken);
        _logger.LogInformation("Visit statistics database initialized");
    }

    public static bool IsBotUserAgent(string? userAgent) =>
        !string.IsNullOrWhiteSpace(userAgent) &&
        BotUserAgentIndicators.Any(indicator => userAgent.Contains(indicator, StringComparison.OrdinalIgnoreCase));

    public async Task RecordVisitAsync(string visitorId, CancellationToken cancellationToken = default)
    {
        var visitorIdHash = Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(visitorId)));
        var visitDate = DateOnly.FromDateTime(DateTime.UtcNow)
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO VisitEvents (VisitDate, VisitorIdHash) VALUES ($visitDate, $visitorIdHash);";
        command.Parameters.AddWithValue("$visitDate", visitDate);
        command.Parameters.AddWithValue("$visitorIdHash", visitorIdHash);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<VisitStatisticsResponse> GetStatisticsAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await DeleteExpiredVisitsAsync(connection, cancellationToken);

        long totalVisits;
        long uniqueVisitors;
        await using (var totalsCommand = connection.CreateCommand())
        {
            totalsCommand.CommandText = "SELECT COUNT(*), COUNT(DISTINCT VisitorIdHash) FROM VisitEvents;";
            await using var reader = await totalsCommand.ExecuteReaderAsync(cancellationToken);
            await reader.ReadAsync(cancellationToken);
            totalVisits = reader.GetInt64(0);
            uniqueVisitors = reader.GetInt64(1);
        }

        var days = new List<VisitDayResponse>();
        await using (var daysCommand = connection.CreateCommand())
        {
            daysCommand.CommandText = """
                SELECT VisitDate, COUNT(*), COUNT(DISTINCT VisitorIdHash)
                FROM VisitEvents
                GROUP BY VisitDate
                ORDER BY VisitDate DESC
                LIMIT 365;
                """;
            await using var reader = await daysCommand.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                days.Add(new VisitDayResponse(
                    DateOnly.ParseExact(reader.GetString(0), "yyyy-MM-dd", CultureInfo.InvariantCulture),
                    reader.GetInt64(1),
                    reader.GetInt64(2)));
            }
        }

        return new VisitStatisticsResponse(totalVisits, uniqueVisitors, days);
    }

    private static async Task DeleteExpiredVisitsAsync(
        SqliteConnection connection,
        CancellationToken cancellationToken)
    {
        var cutoffDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-365)
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM VisitEvents WHERE VisitDate < $cutoffDate;";
        command.Parameters.AddWithValue("$cutoffDate", cutoffDate);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
