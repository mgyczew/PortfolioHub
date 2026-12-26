using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using PortfolioHub.Models;
using PortfolioHub.Services;

namespace PortfolioHub.Tests;

[TestClass]
public sealed class SsoLaunchServiceTests
{
    [TestMethod]
    public void CreateTicketProducesAValidHs256Ticket()
    {
        var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Wake:Sso:test-project:Username"] = "TestSubject",
                ["Wake:Sso:test-project:SharedSecret"] = secret
            })
            .Build();
        var project = new ProjectDefinition(
            "test-project",
            "Test Project",
            "A project used by the SSO test.",
            Array.Empty<string>(),
            "https://target.example/",
            SsoEndpoint: "https://target.example/sso/consume");
        var service = new SsoLaunchService(
            configuration,
            new TestHttpClientFactory(),
            new TestWebHostEnvironment(FindRepositoryRoot()),
            NullLogger<SsoLaunchService>.Instance);

        var launch = service.CreateTicket(project);

        Assert.IsNotNull(launch);
        Assert.AreEqual("https://target.example/sso/consume", launch.Action);
        var segments = launch.Ticket.Split('.');
        Assert.AreEqual(3, segments.Length);
        using var header = JsonDocument.Parse(Base64UrlDecode(segments[0]));
        using var payload = JsonDocument.Parse(Base64UrlDecode(segments[1]));
        var claims = payload.RootElement;
        var signingKey = Encoding.UTF8.GetBytes(secret);

        Assert.AreEqual("HS256", header.RootElement.GetProperty("alg").GetString());
        Assert.AreEqual("JWT", header.RootElement.GetProperty("typ").GetString());
        Assert.AreEqual("PortfolioHub", claims.GetProperty("iss").GetString());
        Assert.AreEqual("test-project", claims.GetProperty("aud").GetString());
        Assert.AreEqual("TestSubject", claims.GetProperty("sub").GetString());
        Assert.AreEqual(60L, claims.GetProperty("exp").GetInt64() - claims.GetProperty("iat").GetInt64());
        Assert.IsFalse(string.IsNullOrWhiteSpace(claims.GetProperty("jti").GetString()));
        Assert.IsTrue(HasValidSignature(launch.Ticket, signingKey));

        var tamperedSegments = segments.ToArray();
        var firstSignatureCharacter = tamperedSegments[2][0];
        tamperedSegments[2] = (firstSignatureCharacter == 'A' ? 'B' : 'A') + tamperedSegments[2][1..];
        Assert.IsFalse(HasValidSignature(string.Join('.', tamperedSegments), signingKey));
    }

    private static bool HasValidSignature(string ticket, byte[] signingKey)
    {
        var segments = ticket.Split('.');
        if (segments.Length != 3)
            return false;

        var signingInput = Encoding.ASCII.GetBytes($"{segments[0]}.{segments[1]}");
        var expectedSignature = HMACSHA256.HashData(signingKey, signingInput);
        return CryptographicOperations.FixedTimeEquals(expectedSignature, Base64UrlDecode(segments[2]));
    }

    private static byte[] Base64UrlDecode(string value)
    {
        var base64 = value.Replace('-', '+').Replace('_', '/');
        base64 = (base64.Length % 4) switch
        {
            2 => base64 + "==",
            3 => base64 + "=",
            _ => base64
        };
        return Convert.FromBase64String(base64);
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PortfolioHub.csproj")))
            directory = directory.Parent;

        return directory?.FullName ?? throw new DirectoryNotFoundException("PortfolioHub.csproj was not found.");
    }

    private sealed class TestHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }

    private sealed class TestWebHostEnvironment(string rootPath) : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "PortfolioHub";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = Path.Combine(rootPath, "wwwroot");
        public string EnvironmentName { get; set; } = "Testing";
        public string ContentRootPath { get; set; } = rootPath;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
