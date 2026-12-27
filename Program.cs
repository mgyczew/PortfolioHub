using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.HttpOverrides;
using PortfolioHub.Endpoints;
using PortfolioHub.Models;
using PortfolioHub.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
    options.ForwardLimit = 1;
});
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("wake-by-ip", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
});

builder.Services.AddSingleton<IProjectsService, ProjectsService>();
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient<IGitHubRepositoryMetadataService, GitHubRepositoryMetadataService>(client =>
{
    client.BaseAddress = new Uri("https://api.github.com/");
    client.DefaultRequestHeaders.UserAgent.ParseAdd("PortfolioHub/1.0");
    client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    client.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
    client.Timeout = TimeSpan.FromSeconds(5);
});
builder.Services.AddSingleton<IWakeService, WakeService>();
builder.Services.AddSingleton<VisitTracker>();
builder.Services.AddSingleton<SsoLaunchService>();

var wakeTimeoutSeconds = builder.Configuration.GetValue("Wake:TimeoutSeconds", 90);
if (wakeTimeoutSeconds <= 0)
    throw new InvalidOperationException("Wake:TimeoutSeconds must be greater than zero.");

builder.Services.AddHttpClient("ProjectWake", client =>
    client.Timeout = TimeSpan.FromSeconds(wakeTimeoutSeconds));

var app = builder.Build();
await app.Services.GetRequiredService<VisitTracker>().InitializeAsync();

app.Use(async (context, next) =>
{
    if (context.Request.Path == "/healthz")
    {
        var forwardedForEntryCount = context.Request.Headers["X-Forwarded-For"]
            .ToString()
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Length;
        app.Logger.LogInformation(
            "Forwarded-header diagnostics: transport peer {TransportPeer}; X-Forwarded-For entries {ForwardedForEntryCount}",
            context.Connection.RemoteIpAddress,
            forwardedForEntryCount);
    }

    await next();

    if (context.Request.Path == "/healthz")
    {
        app.Logger.LogInformation(
            "Forwarded-header diagnostics after processing: client address {ClientAddress}",
            context.Connection.RemoteIpAddress);
    }
});
app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseRouting();
app.UseRateLimiter();
app.Use(async (context, next) =>
{
    if (HttpMethods.IsGet(context.Request.Method) && context.Request.Path == "/" &&
        !VisitTracker.IsBotUserAgent(context.Request.Headers.UserAgent.ToString()))
    {
        const string visitorCookieName = "portfolio_visitor";
        var visitorId = context.Request.Cookies[visitorCookieName];
        if (string.IsNullOrWhiteSpace(visitorId))
        {
            visitorId = Guid.NewGuid().ToString("N");
            context.Response.Cookies.Append(visitorCookieName, visitorId, new CookieOptions
            {
                HttpOnly = true,
                IsEssential = true,
                SameSite = SameSiteMode.Lax,
                Secure = context.Request.IsHttps,
                Expires = DateTimeOffset.UtcNow.AddYears(1)
            });
        }

        try
        {
            await context.RequestServices.GetRequiredService<VisitTracker>()
                .RecordVisitAsync(visitorId, context.RequestAborted);
        }
        catch (Exception exception)
        {
            app.Logger.LogWarning(exception, "Failed to record visit for the home page request");
        }
    }

    await next();
});
app.UseDefaultFiles();
app.UseStaticFiles();

if (app.Environment.IsDevelopment())
    app.MapOpenApi();

app.MapGet("/healthz", () => TypedResults.Ok(new { status = "ok" }))
    .WithName("HealthCheck")
    .WithSummary("Check whether the portfolio hub is healthy");
app.MapGet("/api/analytics", async Task<Microsoft.AspNetCore.Http.HttpResults.Ok<VisitStatisticsResponse>> (
        VisitTracker tracker, CancellationToken cancellationToken) =>
        TypedResults.Ok(await tracker.GetStatisticsAsync(cancellationToken)))
    .WithName("GetVisitStatistics")
    .WithSummary("Get persistent SQLite visit totals and a list of visits grouped by date")
    .Produces<VisitStatisticsResponse>(StatusCodes.Status200OK);
app.MapProjectEndpoints();

app.Run();

public partial class Program { }
