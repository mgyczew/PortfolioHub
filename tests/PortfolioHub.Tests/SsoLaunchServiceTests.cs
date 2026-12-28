using System.Net;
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
        using var clientFactory = new TestHttpClientFactory();
        var service = new SsoLaunchService(
            configuration,
            clientFactory,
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

    [TestMethod]
    public void InvestorChatUsesRequestedSecretSettingAndKeepsExistingAudience()
    {
        var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Wake:Sso:InvestorChat:Username"] = "TestUser",
                ["Wake:Sso:InvestorChat:SharedSecret"] = secret
            })
            .Build();
        var project = new ProjectDefinition(
            "investor-chat",
            "InvestorChat",
            "A project used by the SSO test.",
            Array.Empty<string>(),
            "https://investorchat.example/",
            SsoEndpoint: "https://investorchat.example/sso/consume");
        using var clientFactory = new TestHttpClientFactory();
        var service = new SsoLaunchService(
            configuration,
            clientFactory,
            new TestWebHostEnvironment(FindRepositoryRoot()),
            NullLogger<SsoLaunchService>.Instance);

        var launch = service.CreateTicket(project);

        Assert.IsNotNull(launch);
        var segments = launch.Ticket.Split('.');
        using var payload = JsonDocument.Parse(Base64UrlDecode(segments[1]));
        Assert.AreEqual("investor-chat", payload.RootElement.GetProperty("aud").GetString());
        Assert.AreEqual("TestUser", payload.RootElement.GetProperty("sub").GetString());
        Assert.IsTrue(HasValidSignature(launch.Ticket, Encoding.UTF8.GetBytes(secret)));
    }

    [TestMethod]
    public void TextAnalyzerWithAIUsesDisplayNameSettingAndKeepsExistingAudience()
    {
        var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Wake:Sso:TextAnalyzerWithAI:Username"] = "TestUser",
                ["Wake:Sso:TextAnalyzerWithAI:SharedSecret"] = secret
            })
            .Build();
        var project = new ProjectDefinition(
            "tender-ai",
            "TextAnalyzerWithAI",
            "A project used by the SSO test.",
            Array.Empty<string>(),
            "https://textanalyzerwithai.onrender.com/",
            SsoEndpoint: "https://textanalyzerwithai.onrender.com/sso/consume");
        using var clientFactory = new TestHttpClientFactory();
        var service = new SsoLaunchService(
            configuration,
            clientFactory,
            new TestWebHostEnvironment(FindRepositoryRoot()),
            NullLogger<SsoLaunchService>.Instance);

        var launch = service.CreateTicket(project);

        Assert.IsNotNull(launch);
        Assert.AreEqual("https://textanalyzerwithai.onrender.com/sso/consume", launch.Action);
        var segments = launch.Ticket.Split('.');
        using var payload = JsonDocument.Parse(Base64UrlDecode(segments[1]));
        Assert.AreEqual("tender-ai", payload.RootElement.GetProperty("aud").GetString());
        Assert.AreEqual("TestUser", payload.RootElement.GetProperty("sub").GetString());
        Assert.IsTrue(HasValidSignature(launch.Ticket, Encoding.UTF8.GetBytes(secret)));
    }

    [TestMethod]
    public async Task PrepareLaunchRetriesSleepingFrontendBeforeCreatingTicket()
    {
        var attempts = 0;
        using var clientFactory = new TestHttpClientFactory((request, _) =>
        {
            Assert.AreEqual("https://frontend.example/", request.RequestUri!.AbsoluteUri);
            var attempt = Interlocked.Increment(ref attempts);
            return Task.FromResult(new HttpResponseMessage(
                attempt == 1 ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK));
        });
        var service = CreateSsoLaunchService(clientFactory, timeoutSeconds: 5);
        var project = CreateSsoProject("https://frontend.example/", null,
            "https://frontend.example/sso/consume");

        var ticket = await service.PrepareLaunchAsync(project, CancellationToken.None);

        Assert.IsNotNull(ticket);
        Assert.AreEqual(2, attempts);
        Assert.AreEqual("https://frontend.example/sso/consume", ticket.Action);
    }

    [TestMethod]
    public async Task PrepareLaunchWakesFrontendAndRetriesSleepingBackendConcurrently()
    {
        var startedRequests = 0;
        var frontendAttempts = 0;
        var backendAttempts = 0;
        var bothRequestsStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var clientFactory = new TestHttpClientFactory(async (request, cancellationToken) =>
        {
            var host = request.RequestUri!.Host;
            if (Interlocked.Increment(ref startedRequests) == 2)
                bothRequestsStarted.TrySetResult(true);
            await bothRequestsStarted.Task.WaitAsync(TimeSpan.FromSeconds(2), cancellationToken);

            if (host == "frontend.example")
                Interlocked.Increment(ref frontendAttempts);
            if (host == "backend.example" && Interlocked.Increment(ref backendAttempts) == 1)
                return new HttpResponseMessage(HttpStatusCode.BadGateway);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var service = CreateSsoLaunchService(clientFactory, timeoutSeconds: 5);
        var project = CreateSsoProject(
            "https://frontend.example/",
            "https://backend.example/",
            "https://backend.example/sso/consume");

        var ticket = await service.PrepareLaunchAsync(project, CancellationToken.None);

        Assert.IsNotNull(ticket);
        Assert.AreEqual(1, frontendAttempts);
        Assert.AreEqual(2, backendAttempts);
        Assert.AreEqual(3, startedRequests);
    }

    [TestMethod]
    public async Task PrepareLaunchCreatesNoTicketWhenSharedWakeTimeoutExpires()
    {
        var attempts = 0;
        using var clientFactory = new TestHttpClientFactory(async (_, cancellationToken) =>
        {
            Interlocked.Increment(ref attempts);
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var service = CreateSsoLaunchService(clientFactory, timeoutSeconds: 1);
        var project = CreateSsoProject("https://frontend.example/", null,
            "https://frontend.example/sso/consume");

        var ticket = await service.PrepareLaunchAsync(project, CancellationToken.None);

        Assert.IsNull(ticket);
        Assert.AreEqual(1, attempts);
    }

    private static SsoLaunchService CreateSsoLaunchService(
        TestHttpClientFactory clientFactory,
        int timeoutSeconds)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Wake:TimeoutSeconds"] = timeoutSeconds.ToString(),
                ["Wake:Sso:test-project:Username"] = "TestSubject",
                ["Wake:Sso:test-project:SharedSecret"] = Convert.ToHexString(RandomNumberGenerator.GetBytes(32))
            })
            .Build();
        return new SsoLaunchService(
            configuration,
            clientFactory,
            new TestWebHostEnvironment(FindRepositoryRoot()),
            NullLogger<SsoLaunchService>.Instance);
    }

    private static ProjectDefinition CreateSsoProject(string url, string? wakeUrl, string ssoEndpoint) =>
        new("test-project", "Test Project", "A test project.", Array.Empty<string>(), url,
            SsoEndpoint: ssoEndpoint, WakeUrl: wakeUrl);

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

    private sealed class TestHttpClientFactory(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>? sendAsync = null)
        : IHttpClientFactory, IDisposable
    {
        private readonly HttpClient _client = new(new TestHttpMessageHandler(sendAsync ??
            ((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)))))
        {
            Timeout = Timeout.InfiniteTimeSpan
        };

        public HttpClient CreateClient(string name) => _client;

        public void Dispose() => _client.Dispose();
    }

    private sealed class TestHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> sendAsync) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) => sendAsync(request, cancellationToken);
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
