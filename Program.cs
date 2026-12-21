using System.Text.Json.Serialization;
using PortfolioHub.Endpoints;
using PortfolioHub.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddSingleton<IProjectsService, ProjectsService>();
builder.Services.AddSingleton<IWakeService, WakeService>();
builder.Services.AddSingleton<PortfolioActivity>();
builder.Services.AddHostedService<WakeBackgroundService>();

var wakeTimeoutSeconds = builder.Configuration.GetValue("Wake:TimeoutSeconds", 90);
if (wakeTimeoutSeconds <= 0)
    throw new InvalidOperationException("Wake:TimeoutSeconds must be greater than zero.");

builder.Services.AddHttpClient("ProjectWake", client =>
    client.Timeout = TimeSpan.FromSeconds(wakeTimeoutSeconds));

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.Use(async (context, next) =>
{
    if (HttpMethods.IsGet(context.Request.Method) && context.Request.Path == "/")
        context.RequestServices.GetRequiredService<PortfolioActivity>().RecordVisit();

    await next();
});
app.UseDefaultFiles();
app.UseStaticFiles();

if (app.Environment.IsDevelopment())
    app.MapOpenApi();

app.MapGet("/healthz", () => TypedResults.Ok(new { status = "ok" }))
    .WithName("HealthCheck")
    .WithSummary("Check whether the portfolio hub is healthy");
app.MapProjectEndpoints();

app.Run();
