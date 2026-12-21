using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using PortfolioHub.Models;

namespace PortfolioHub.Services;

public sealed class SsoLaunchService(
    IConfiguration configuration,
    IHttpClientFactory httpClientFactory,
    ILogger<SsoLaunchService> logger)
{
    private const string Issuer = "PortfolioHub";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan TicketLifetime = TimeSpan.FromSeconds(60);

    public string? GetLaunchPath(ProjectDefinition project) =>
        project.SsoEndpoint is not null && HasCredentials(project)
            ? $"/launch/{Uri.EscapeDataString(project.Id)}"
            : null;

    public bool HasCredentials(ProjectDefinition project)
    {
        var secret = configuration[$"Wake:Sso:{project.Id}:SharedSecret"];
        var hasSubject = project.Id == "course-platform" ||
                         !string.IsNullOrWhiteSpace(configuration[$"Wake:Sso:{project.Id}:Username"]);
        return project.SsoEndpoint is not null &&
               hasSubject &&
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

    public SsoLaunchDocument? CreateDocument(ProjectDefinition project)
    {
        if (!HasCredentials(project) || !Uri.TryCreate(project.SsoEndpoint, UriKind.Absolute, out var endpoint))
            return null;

        var now = DateTimeOffset.UtcNow;
        var subject = project.Id == "course-platform"
            ? "TestUser"
            : configuration[$"Wake:Sso:{project.Id}:Username"]!;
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
        var token = $"{signingInput}.{Base64UrlEncode(signature)}";
        var nonce = Base64UrlEncode(RandomNumberGenerator.GetBytes(18));
        var action = HtmlEncoder.Default.Encode(endpoint.AbsoluteUri);
        var encodedToken = HtmlEncoder.Default.Encode(token);
        var encodedNonce = HtmlEncoder.Default.Encode(nonce);
        var html = $"<!doctype html><html lang=\"pl\"><meta charset=\"utf-8\"><meta name=\"referrer\" content=\"no-referrer\"><title>Logowanie…</title><body><p>Logowanie do {HtmlEncoder.Default.Encode(project.Name)}…</p><form id=\"sso\" method=\"post\" action=\"{action}\"><input type=\"hidden\" name=\"ticket\" value=\"{encodedToken}\"><button type=\"submit\">Kontynuuj</button></form><script nonce=\"{encodedNonce}\">document.getElementById('sso').requestSubmit();</script></body></html>";

        return new SsoLaunchDocument(html, nonce, endpoint.GetLeftPart(UriPartial.Authority));
    }

    private static string Base64UrlEncode(byte[] value) =>
        Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

public sealed record SsoLaunchDocument(string Html, string Nonce, string AllowedOrigin);
