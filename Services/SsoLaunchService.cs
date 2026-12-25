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
    private const string LaunchPageTemplate = """
        <!doctype html>
        <html lang="pl">
        <head>
          <meta charset="utf-8">
          <meta name="viewport" content="width=device-width, initial-scale=1">
          <meta name="referrer" content="no-referrer">
          <meta name="theme-color" content="#111326">
          <title>Otwieranie projektu | Portfolio Hub</title>
          <style nonce="{{nonce}}">
            :root { color-scheme: dark; font-family: Inter, ui-sans-serif, system-ui, -apple-system, BlinkMacSystemFont, "Segoe UI", sans-serif; background: #111326; color: #f5f5ff; }
            * { box-sizing: border-box; }
            body { min-height: 100vh; margin: 0; display: grid; place-items: center; padding: 24px; overflow: hidden; background: radial-gradient(ellipse at 50% 42%, #282354 0%, #17182f 42%, #10111e 100%); }
            body::before, body::after { content: ""; position: fixed; width: 320px; height: 320px; border-radius: 50%; filter: blur(85px); opacity: .22; pointer-events: none; }
            body::before { top: -150px; left: -100px; background: #826cff; }
            body::after { right: -140px; bottom: -170px; background: #3d9dce; }
            .launch-card { position: relative; width: min(100%, 460px); padding: 42px 38px 34px; text-align: center; border: 1px solid rgba(255,255,255,.12); border-radius: 28px; background: linear-gradient(145deg, rgba(34,35,66,.94), rgba(23,24,43,.94)); box-shadow: 0 28px 90px rgba(0,0,0,.38), inset 0 1px rgba(255,255,255,.07); animation: card-appear .55s cubic-bezier(.2,.75,.25,1) both; }
            .brand { display: flex; align-items: center; justify-content: center; gap: 10px; color: #c6c5df; font-size: .72rem; font-weight: 750; letter-spacing: .16em; }
            .brand-mark { display: grid; width: 30px; height: 30px; place-items: center; border: 1px solid rgba(170,157,255,.42); border-radius: 10px; color: #c1b8ff; background: rgba(131,111,255,.13); font-size: .68rem; letter-spacing: -.06em; }
            .visual { width: 130px; height: 130px; display: grid; place-items: center; margin: 32px auto 25px; border: 1px solid rgba(174,160,255,.18); border-radius: 50%; background: radial-gradient(circle, rgba(131,111,255,.17), rgba(131,111,255,.025) 68%); box-shadow: 0 0 55px rgba(124,102,255,.12); }
            .hourglass { width: 68px; height: 68px; color: #c4baff; filter: drop-shadow(0 0 12px rgba(174,157,255,.34)); animation: glass-turn 3.6s ease-in-out infinite; }
            .glass-frame { fill: none; stroke: currentColor; stroke-width: 2.5; stroke-linecap: round; stroke-linejoin: round; }
            .sand-top, .sand-bottom { fill: #9c87ff; }
            .sand-top { transform-box: fill-box; transform-origin: center; animation: sand-fall 3.6s ease-in-out infinite; }
            .sand-bottom { transform-box: fill-box; transform-origin: center bottom; animation: sand-fill 3.6s ease-in-out infinite; }
            .eyebrow { margin: 0 0 10px; color: #a99aff; font-size: .68rem; font-weight: 750; letter-spacing: .18em; }
            h1 { margin: 0; font-size: clamp(1.55rem, 6vw, 1.95rem); line-height: 1.2; letter-spacing: -.045em; }
            .project-name { margin: 11px 0 0; color: #d0caff; font-size: 1rem; font-weight: 650; }
            .hint { min-height: 48px; margin: 14px 0 22px; color: #a8a9c1; font-size: .91rem; line-height: 1.6; }
            .progress-track { height: 4px; overflow: hidden; border-radius: 99px; background: rgba(255,255,255,.09); }
            .progress-track span { display: block; width: 42%; height: 100%; border-radius: inherit; background: linear-gradient(90deg, #7967ef, #c4baff); box-shadow: 0 0 15px rgba(164,145,255,.6); animation: progress-sweep 1.35s ease-in-out infinite alternate; }
            form { margin-top: 22px; }
            .continue { padding: 0; border: 0; color: #aaa2db; background: transparent; font: inherit; font-size: .8rem; cursor: pointer; }
            .continue:hover { color: #fff; text-decoration: underline; text-underline-offset: 3px; }
            .continue:focus-visible { outline: 2px solid #b9adff; outline-offset: 5px; border-radius: 2px; }
            @keyframes card-appear { from { opacity: 0; transform: translateY(12px) scale(.985); } to { opacity: 1; transform: translateY(0) scale(1); } }
            @keyframes glass-turn { 0%, 43% { transform: rotate(0); } 55%, 94% { transform: rotate(180deg); } 100% { transform: rotate(180deg); } }
            @keyframes sand-fall { 0%, 8% { opacity: 1; transform: scaleY(1); } 43%, 52% { opacity: .12; transform: scaleY(.08); } 90%, 100% { opacity: 1; transform: scaleY(1); } }
            @keyframes sand-fill { 0%, 8% { transform: scaleY(.15); } 43%, 52% { transform: scaleY(1); } 90%, 100% { transform: scaleY(.15); } }
            @keyframes progress-sweep { from { transform: translateX(-115%); } to { transform: translateX(245%); } }
            @media (max-width: 480px) { .launch-card { padding: 34px 24px 28px; border-radius: 23px; } .visual { margin-top: 28px; } }
            @media (prefers-reduced-motion: reduce) { *, *::before, *::after { animation-duration: .01ms !important; animation-iteration-count: 1 !important; scroll-behavior: auto !important; } }
          </style>
        </head>
        <body>
          <main class="launch-card" aria-labelledby="launch-title">
            <div class="brand"><span class="brand-mark" aria-hidden="true">PH</span><span>PORTFOLIO HUB</span></div>
            <div class="visual" aria-hidden="true">
              <svg class="hourglass" viewBox="0 0 64 64" role="img">
                <path class="glass-frame" d="M20 8h24M20 56h24M22 9c0 12 4 17 10 23-6 6-10 11-10 23m20-46c0 12-4 17-10 23 6 6 10 11 10 23" />
                <path class="sand-top" d="M25 14h14c-.6 5.5-2.8 9.8-7 13-4.2-3.2-6.4-7.5-7-13Z" />
                <path class="sand-bottom" d="M25 50h14c-.6-5.5-2.8-9.8-7-13-4.2 3.2-6.4 7.5-7 13Z" />
              </svg>
            </div>
            <p class="eyebrow">BEZPIECZNE POŁĄCZENIE</p>
            <h1 id="launch-title">Przygotowujemy połączenie</h1>
            <p class="project-name">{{project}}</p>
            <p id="launch-status" class="hint" role="status" aria-live="polite">Uruchamiamy aplikację i przygotowujemy bezpieczne przekierowanie.</p>
            <div class="progress-track" aria-hidden="true"><span></span></div>
            <form id="sso" method="post" action="{{action}}">
              <input id="ticket" type="hidden" name="ticket" value="">
              <button id="continue-button" class="continue" type="submit">Łączymy z aplikacją…</button>
            </form>
          </main>
          <script nonce="{{nonce}}">
            const form = document.getElementById('sso');
            const ticketField = document.getElementById('ticket');
            const statusMessage = document.getElementById('launch-status');
            const continueButton = document.getElementById('continue-button');
            let preparing = false;

            async function prepareLaunch() {
              if (preparing) return;
              preparing = true;
              continueButton.disabled = true;
              continueButton.textContent = 'Łączymy z aplikacją…';
              try {
                const response = await fetch('{{prepareUrl}}', {
                  method: 'POST',
                  headers: { Accept: 'application/json' },
                  cache: 'no-store'
                });
                if (!response.ok) {
                  const problem = await response.json().catch(() => null);
                  throw new Error(problem?.detail ?? 'Nie udało się połączyć z aplikacją. Spróbuj ponownie.');
                }

                const launch = await response.json();
                form.action = launch.action;
                ticketField.value = launch.ticket;
                statusMessage.textContent = 'Połączenie gotowe. Otwieramy aplikację…';
                form.requestSubmit();
              } catch (error) {
                statusMessage.textContent = error instanceof Error
                  ? error.message
                  : 'Nie udało się połączyć z aplikacją. Spróbuj ponownie.';
                continueButton.disabled = false;
                continueButton.textContent = 'Spróbuj ponownie';
              } finally {
                preparing = false;
              }
            }

            form.addEventListener('submit', event => {
              if (!ticketField.value) {
                event.preventDefault();
                prepareLaunch();
              }
            });
            window.setTimeout(prepareLaunch, 350);
          </script>
        </body>
        </html>
        """;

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

    public SsoLaunchDocument? CreateLaunchPage(ProjectDefinition project)
    {
        if (!HasCredentials(project) || !Uri.TryCreate(project.SsoEndpoint, UriKind.Absolute, out var endpoint))
            return null;

        var nonce = Base64UrlEncode(RandomNumberGenerator.GetBytes(18));
        var preparePath = $"/launch/{Uri.EscapeDataString(project.Id)}/prepare";
        var html = LaunchPageTemplate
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
        return new SsoLaunchTicket(endpoint.AbsoluteUri, $"{signingInput}.{Base64UrlEncode(signature)}");
    }

    private static string Base64UrlEncode(byte[] value) =>
        Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

public sealed record SsoLaunchDocument(string Html, string Nonce, string AllowedFormOrigins);

/// <summary>Contains the signed ticket and its configured form destination.</summary>
public sealed record SsoLaunchTicket(string Action, string Ticket);
