using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;

namespace PortfolioHub.Tests;

[TestClass]
public sealed class HomePageVisitTests
{
    [TestMethod]
    public async Task DatabaseWriteFailureDoesNotFailHomePageRequest()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"portfolio-hub-{Guid.NewGuid():N}.db");
        await CreateFailingVisitDatabaseAsync(databasePath);
        var factory = new HomePageFactory(databasePath);

        try
        {
            using var client = factory.CreateClient();
            using var response = await client.GetAsync("/");
            var content = await response.Content.ReadAsStringAsync();

            Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
            StringAssert.Contains(content, "Portfolio Hub — Michaela");
        }
        finally
        {
            factory.Dispose();
            SqliteConnection.ClearAllPools();
            File.Delete(databasePath);
            File.Delete($"{databasePath}-wal");
            File.Delete($"{databasePath}-shm");
        }
    }

    private static async Task CreateFailingVisitDatabaseAsync(string databasePath)
    {
        await using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = databasePath
        }.ToString());
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE VisitEvents (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                VisitDate TEXT NOT NULL,
                VisitorIdHash TEXT NOT NULL
            );
            CREATE TRIGGER RejectVisitInsert
            BEFORE INSERT ON VisitEvents
            BEGIN
                SELECT RAISE(FAIL, 'simulated visit write failure');
            END;
            """;
        await command.ExecuteNonQueryAsync();
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PortfolioHub.csproj")))
            directory = directory.Parent;

        return directory?.FullName ?? throw new DirectoryNotFoundException("PortfolioHub.csproj was not found.");
    }

    private sealed class HomePageFactory(string databasePath) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseContentRoot(FindRepositoryRoot());
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Data:DatabasePath"] = databasePath
                }));
        }
    }
}
