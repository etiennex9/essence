using Essence.Api;
using Essence.Api.Endpoints;
using Essence.Data;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Essence");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException("ConnectionStrings:Essence is not configured.");
}

// Connects as the read-only essence_reader role.
builder.Services.AddEssenceDbContext(connectionString, o => o.UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking));
// In Development, Clock:Now starts the clock at another moment, to check which stations are left out at another time of day.
builder.Services.AddSingleton(SimulatedTime.For(builder.Environment.IsDevelopment(), builder.Configuration[SimulatedTime.ConfigKey]));
builder.Services.AddSingleton<StationSnapshot>();
// The trends' price history and area patterns, in memory: one copy shared by every request (PriceTimeline).
builder.Services.AddSingleton<PriceTimeline>();
builder.Services.AddSingleton<TrendPatterns>();
builder.Services.AddSingleton<UsuallyCheapCache>();
// Each HTTP client below keeps its handler and renews its connections (HttpHandlers.cs).
builder.Services.AddLastingHttpHandlers();
builder.Services.AddOsrmRouting(builder.Configuration);
builder.Services.AddPhotonGeocoding(builder.Configuration);
builder.Services.AddDataServiceMonitor(
    (builder.Configuration.GetSection(RoutingOptions.SectionName).Get<RoutingOptions>() ?? new RoutingOptions()).StatusUrl,
    (builder.Configuration.GetSection(GeocodingOptions.SectionName).Get<GeocodingOptions>() ?? new GeocodingOptions()).StatusUrl);
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks()
    .AddCheck<IngestHealthCheck>("ingest")
    .AddCheck<RoutingHealthCheck>("routing", HealthStatus.Degraded)
    .AddCheck<GeocodingHealthCheck>("geocoding", HealthStatus.Degraded)
    .AddCheck<HoursHealthCheck>("hours", HealthStatus.Degraded);
builder.Services.AddPerIpRateLimiting(builder.Configuration);
// The Android app's newest release, read from GitHub in the background (AndroidReleases.cs): off without AndroidUpdates:Repository.
builder.Services.AddAndroidReleases(builder.Configuration);
// Who uses the apps (docs/usage.md), written as the essence_usage role, the API's only writes: off without its connection string.
if (builder.Configuration.GetConnectionString("Usage") is { Length: > 0 } usageConnectionString)
{
    builder.Services.AddUsageCounting(usageConnectionString);
}

// How it behaves under load (docs/monitoring.md): /metrics for Prometheus and /health/load for Uptime Kuma, on a port of
// their own (Metrics:Port, 9464) that the web container doesn't forward. 0: off.
builder.Services.AddLoadMetrics(builder.Configuration);

// Essence.Web's nginx forwards /api/ here with the client's address (for the rate limit) and the public scheme, host and
// /api prefix (for the OpenAPI document and Scalar). Trusted only from private networks, where that container lives.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedPrefix;
    foreach (var network in (string[])["10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "fc00::/7"])
    {
        options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
    }
});

var corsOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(cors => cors.AddDefaultPolicy(policy =>
{
    if (corsOrigins.Contains("*"))
    {
        policy.AllowAnyOrigin();
    }
    else
    {
        policy.WithOrigins(corsOrigins);
    }

    policy.WithMethods("GET").AllowAnyHeader();
}));

var app = builder.Build();

// First, so that the metrics port answers nothing else and none of it is rate limited or counted.
app.UseLoadMetrics(builder.Configuration);
app.UseForwardedHeaders();
// After the forwarded headers, so that a browser is told apart by its own address rather than the web container's.
app.UseUsageCounting();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseCors();
app.UseRateLimiter();

app.MapOpenApi();
app.MapScalarApiReference();
app.MapGet("/", (HttpRequest request) => TypedResults.Redirect($"{request.PathBase}/scalar")).ExcludeFromDescription();
// The monitors' endpoints are left out of the load's figures (docs/monitoring.md): asking them isn't the load.
app.MapHealthChecks("/health", IngestHealthCheck.EndpointOptions).DisableHttpMetrics();
// Liveness only, whatever the last import's age: the web container's healthcheck asks for it through its /api/ proxy.
app.MapHealthChecks("/alive", new HealthCheckOptions { Predicate = _ => false }).DisableHttpMetrics();
// The ingest's sources, for a monitor to alert on (docs/alerts.md): apart from /health, so that routing or geocoding
// building their data never alerts, and from /alive, so that a failing source restarts nothing.
app.MapSourceHealthEndpoints();

app.MapStationEndpoints();
app.MapTrendEndpoints();
app.MapPositionEndpoints();
app.MapTripEndpoints();
app.MapPlaceEndpoints();
app.MapDataServiceEndpoints();
app.MapPriceEndpoints();
app.MapImportEndpoints();
app.MapHoursEndpoints();
app.MapClientConfigEndpoints();
app.MapAndroidReleaseEndpoints();

app.Run();

/// <summary>The API's entry point, public for Essence.Api.Tests' WebApplicationFactory.</summary>
public partial class Program;
