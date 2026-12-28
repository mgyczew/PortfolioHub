using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using PortfolioHub.Models;

namespace PortfolioHub.Services;

public sealed class SsoLaunchService(
    IConfiguration configuration,
    IHttpClientFactory httpClientFactory,
    IWebHostEnvironment environment,
    ILogger<SsoLaunchService> logger)
{
    private const string Issuer = "PortfolioHub";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan TicketLifetime = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan WakeRetryDelay = TimeSpan.FromSeconds(1);
    private readonly TimeSpan _wakeTimeout = TimeSpan.FromSeconds(
        configuration.GetValue("Wake:TimeoutSeconds", 90));
    private readonly string _launchPageTemplate =
        File.ReadAllText(Path.Combine(environment.WebRootPath, "sso-launch.html"));

    public string? GetLaunchPath(ProjectDefinition project) =>
        project.SsoEndpoint is not null && HasCredentials(project)
            ? $"/launch/{Uri.EscapeDataString(project.Id)}"
            : null;

    public bool HasCredentials(ProjectDefinition project)
    {
        var ssoConfigurationId = GetSsoConfigurationId(project);
        var secret = configuration[$"Wake:Sso:{ssoConfigurationId}:SharedSecret"];
        var subject = configuration[$"Wake:Sso:{ssoConfigurationId}:Username"];
        return project.SsoEndpoint is not null &&
               !string.IsNullOrWhiteSpace(subject) &&
               !string.IsNullOrWhiteSpace(secret) &&
               Encoding.UTF8.GetByteCount(secret) >= 32;
    }

    private static string GetSsoConfigurationId(ProjectDefinition project) => project.Id switch
    {
        "investor-chat" => "InvestorChat",
        "tender-ai" => "TextAnalyzerWithAI",
        _ => project.Id
    };

    public async Task<SsoLaunchTicket?> PrepareLaunchAsync(
        ProjectDefinition project,
        CancellationToken cancellationToken)
    {
        if (!HasCredentials(project))
            return null;

        using var timeoutCancellation = new CancellationTokenSource(_wakeTimeout);
        using var wakeCancellation = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            timeoutCancellation.Token);
        var client = httpClientFactory.CreateClient("ProjectWake");
        var wakeTasks = GetWakeTargets(project)
            .Select(target => WakeTargetUntilReadyAsync(project.Id, target, client, wakeCancellation))
            .ToArray();
        var results = await Task.WhenAll(wakeTasks);
        cancellationToken.ThrowIfCancellationRequested();

        if (wakeCancellation.IsCancellationRequested || results.Any(ready => !ready))
        {
            logger.LogWarning("Project {ProjectId} was not fully awake; no SSO ticket was created", project.Id);
            return null;
        }

        return CreateTicket(project);
    }

    private async Task<bool> WakeTargetUntilReadyAsync(
        string projectId,
        Uri target,
        HttpClient client,
        CancellationTokenSource wakeCancellation)
    {
        var cancellationToken = wakeCancellation.Token;
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                using var response = await client.GetAsync(
                    target,
                    HttpCompletionOption.ResponseHeadersRead,
                    cancellationToken);
                if (response.IsSuccessStatusCode)
                {
                    logger.LogInformation(
                        "Wake request for project {ProjectId} at {TargetHost} returned HTTP {StatusCode}",
                        projectId,
                        target.Host,
                        (int)response.StatusCode);
                    return true;
                }

                if (!IsRetryableStatusCode(response.StatusCode))
                {
                    logger.LogWarning(
                        "Wake request for project {ProjectId} at {TargetHost} returned non-retryable HTTP {StatusCode}",
                        projectId,
                        target.Host,
                        (int)response.StatusCode);
                    wakeCancellation.Cancel();
                    return false;
                }

                logger.LogInformation(
                    "Wake request for project {ProjectId} at {TargetHost} returned HTTP {StatusCode}; retrying",
                    projectId,
                    target.Host,
                    (int)response.StatusCode);
            }
            catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogInformation(exception, "Wake request for project {ProjectId} at {TargetHost} timed out; retrying",
                    projectId, target.Host);
            }
            catch (HttpRequestException exception) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogInformation(exception, "Wake request for project {ProjectId} at {TargetHost} failed; retrying",
                    projectId, target.Host);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return false;
            }

            try
            {
                await Task.Delay(WakeRetryDelay, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return false;
            }
        }

        return false;
    }

    private static IReadOnlyList<Uri> GetWakeTargets(ProjectDefinition project)
    {
        var targets = new List<Uri> { new(project.Url, UriKind.Absolute) };
        if (!string.IsNullOrWhiteSpace(project.WakeUrl))
            targets.Add(new Uri(project.WakeUrl, UriKind.Absolute));

        var ssoEndpoint = new Uri(project.SsoEndpoint!, UriKind.Absolute);
        var ssoHost = new UriBuilder(ssoEndpoint) { Path = "/", Query = string.Empty, Fragment = string.Empty }.Uri;
        if (!targets.Any(target => string.Equals(target.IdnHost, ssoHost.IdnHost, StringComparison.OrdinalIgnoreCase)))
            targets.Add(ssoHost);

        var distinctTargets = new List<Uri>();
        foreach (var target in targets)
        {
            if (!distinctTargets.Any(existing => IsSameAddress(existing, target)))
                distinctTargets.Add(target);
        }

        return distinctTargets;
    }

    private static bool IsSameAddress(Uri first, Uri second) =>
        string.Equals(first.Scheme, second.Scheme, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(first.IdnHost, second.IdnHost, StringComparison.OrdinalIgnoreCase) &&
        first.Port == second.Port &&
        string.Equals(first.UserInfo, second.UserInfo, StringComparison.Ordinal) &&
        string.Equals(first.AbsolutePath.TrimEnd('/'), second.AbsolutePath.TrimEnd('/'), StringComparison.Ordinal) &&
        string.Equals(first.Query, second.Query, StringComparison.Ordinal);

    private static bool IsRetryableStatusCode(HttpStatusCode statusCode) =>
        statusCode is HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout;

    public SsoLaunchDocument? CreateLaunchPage(ProjectDefinition project)
    {
        if (!HasCredentials(project) || !Uri.TryCreate(project.SsoEndpoint, UriKind.Absolute, out var endpoint))
            return null;

        var nonce = Base64UrlEncode(RandomNumberGenerator.GetBytes(18));
        var preparePath = $"/launch/{Uri.EscapeDataString(project.Id)}/prepare";
        var html = _launchPageTemplate
            .Replace("{{nonce}}", HtmlEncoder.Default.Encode(nonce), StringComparison.Ordinal)
            .Replace("{{project}}", HtmlEncoder.Default.Encode(project.Name), StringComparison.Ordinal)
            .Replace("{{action}}", HtmlEncoder.Default.Encode(endpoint.AbsoluteUri), StringComparison.Ordinal)
            .Replace("{{prepareUrl}}", HtmlEncoder.Default.Encode(preparePath), StringComparison.Ordinal);
        var allowedFormOrigins = new List<string> { endpoint.GetLeftPart(UriPartial.Authority) };
        if (Uri.TryCreate(project.Url, UriKind.Absolute, out var projectUri) &&
            projectUri.Scheme == Uri.UriSchemeHttps)
            allowedFormOrigins.Add(projectUri.GetLeftPart(UriPartial.Authority));

        return new SsoLaunchDocument(
            html,
            nonce,
            string.Join(' ', allowedFormOrigins.Distinct(StringComparer.OrdinalIgnoreCase)));
    }

    public SsoLaunchTicket? CreateTicket(ProjectDefinition project)
    {
        if (!HasCredentials(project) || !Uri.TryCreate(project.SsoEndpoint, UriKind.Absolute, out var endpoint))
            return null;

        var now = DateTimeOffset.UtcNow;
        var ssoConfigurationId = GetSsoConfigurationId(project);
        var subject = configuration[$"Wake:Sso:{ssoConfigurationId}:Username"]!;
        var secret = configuration[$"Wake:Sso:{ssoConfigurationId}:SharedSecret"]!;
        var header = Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(new { alg = "HS256", typ = "JWT" }, JsonOptions));
        var payload = Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(new
        {
            iss = Issuer,
            aud = project.Id,
            sub = subject,
            iat = now.ToUnixTimeSeconds(),
            exp = now.Add(TicketLifetime).ToUnixTimeSeconds(),
            jti = Base64UrlEncode(RandomNumberGenerator.GetBytes(32))
        }, JsonOptions));
        var signingInput = $"{header}.{payload}";
        var signature = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.ASCII.GetBytes(signingInput));
        return new SsoLaunchTicket(endpoint.AbsoluteUri, $"{signingInput}.{Base64UrlEncode(signature)}");
    }

    private static string Base64UrlEncode(byte[] value) =>
        Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

public sealed record SsoLaunchDocument(string Html, string Nonce, string AllowedFormOrigins);

/// <summary>Contains the signed ticket and its configured form destination.</summary>
public sealed record SsoLaunchTicket(string Action, string Ticket);
