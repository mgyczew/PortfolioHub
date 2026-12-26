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
    private readonly string _launchPageTemplate =
        File.ReadAllText(Path.Combine(environment.WebRootPath, "sso-launch.html"));

    public string? GetLaunchPath(ProjectDefinition project) =>
        project.SsoEndpoint is not null && HasCredentials(project)
            ? $"/launch/{Uri.EscapeDataString(project.Id)}"
            : null;

    public bool HasCredentials(ProjectDefinition project)
    {
        var secret = configuration[$"Wake:Sso:{project.Id}:SharedSecret"];
        var subject = configuration[$"Wake:Sso:{project.Id}:Username"];
        return project.SsoEndpoint is not null &&
               !string.IsNullOrWhiteSpace(subject) &&
               !string.IsNullOrWhiteSpace(secret) &&
               Encoding.UTF8.GetByteCount(secret) >= 32;
    }

    public async Task<bool> WakeBackendAsync(ProjectDefinition project, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(project.WakeUrl))
            return true;

        try
        {
            var client = httpClientFactory.CreateClient("ProjectWake");
            using var response = await client.GetAsync(
                project.WakeUrl,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
            if (response.IsSuccessStatusCode)
                return true;

            logger.LogWarning(
                "Backend wake request for project {ProjectId} returned HTTP {StatusCode}",
                project.Id,
                (int)response.StatusCode);
            return false;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException exception)
        {
            logger.LogWarning(exception, "Backend wake request timed out for project {ProjectId}", project.Id);
            return false;
        }
        catch (HttpRequestException exception)
        {
            logger.LogWarning(exception, "Backend wake request failed for project {ProjectId}", project.Id);
            return false;
        }
    }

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
        var subject = configuration[$"Wake:Sso:{project.Id}:Username"]!;
        var secret = configuration[$"Wake:Sso:{project.Id}:SharedSecret"]!;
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
