using Microsoft.AspNetCore.Http.Features;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;

namespace Essence.Api;

/// <summary>
/// How the API behaves under load (docs/monitoring.md), on a port of its own (<c>Metrics:Port</c>, 9464) that the web
/// container never forwards, so neither is public: <c>/metrics</c>, every figure below in Prometheus's format for Grafana,
/// and <c>/health/load</c> (<see cref="LoadMonitor"/>), the last few minutes judged, for Uptime Kuma to alert on. Nothing
/// else answers on that port, and nothing a request says (its path, query string or address) goes into a figure: requests
/// are told apart by their route's template only (<c>/stations/{id}</c>) and by <see cref="ClientOf">which app sent them</see>.
/// </summary>
public static class LoadMetrics
{
    public const string PortKey = "Metrics:Port";

    public const int DefaultPort = 9464;

    /// <summary>The tag each request's figures get (<see cref="ClientOf"/>): <c>essence_client</c> in Prometheus.</summary>
    public const string ClientTag = "essence.client";

    public const string AndroidClient = "android";

    public const string WebClient = "web";

    public const string OtherClient = "other";

    /// <summary>The figures exported, all of them .NET's and Npgsql's own.</summary>
    public static IReadOnlyList<string> Meters { get; } =
    [
        // Requests: how many, how long they took, by route, status and app, and how many are being answered.
        "Microsoft.AspNetCore.Hosting",
        // Connections: open, waiting to be accepted, turned away.
        "Microsoft.AspNetCore.Server.Kestrel",
        // Requests let through or turned away (429) by each rate limit (RateLimiting.cs).
        "Microsoft.AspNetCore.RateLimiting",
        // Exceptions the API answered with a 500.
        "Microsoft.AspNetCore.Diagnostics",
        // The process: CPU time, memory, garbage collections and their pauses, the thread pool's queue, lock contention.
        "System.Runtime",
        // Calls to routing, the address search and GitHub: how long they took, how many are waiting for a connection.
        "System.Net.Http",
        // The database: connections in use, idle and waited for, and how long they took to get.
        "Npgsql",
    ];

    /// <summary>The port, or 0 when it's turned off (<c>Metrics:Port</c> 0), and with it <c>/metrics</c> and <c>/health/load</c>.</summary>
    public static int PortOf(IConfiguration configuration) => Math.Max(0, configuration.GetValue(PortKey, DefaultPort));

    /// <summary>Collects the figures and starts <see cref="LoadMonitor"/>'s; nothing when the port is turned off.</summary>
    public static IServiceCollection AddLoadMetrics(this IServiceCollection services, IConfiguration configuration)
    {
        if (PortOf(configuration) == 0)
        {
            return services;
        }

        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService("essence-api"))
            .WithMetrics(metrics => metrics.AddMeter([.. Meters]).AddPrometheusExporter());
        var settings = LoadHealthSettings.From(configuration);
        services.AddSingleton(provider => new LoadMonitor(
            provider.GetRequiredService<TimeProvider>(),
            settings,
            LoadProbes.Process,
            provider.GetRequiredService<System.Diagnostics.Metrics.IMeterFactory>()));
        return services;
    }

    /// <summary>
    /// <c>/metrics</c> and <c>/health/load</c> on <see cref="PortOf">the port</see>, and a 404 for anything else asked there;
    /// first, so that none of it is rate limited or counted. Their requests are left out of the figures: a monitor asking
    /// isn't the load.
    /// </summary>
    public static IApplicationBuilder UseLoadMetrics(this IApplicationBuilder app, IConfiguration configuration)
    {
        var port = PortOf(configuration);
        if (port == 0)
        {
            return app;
        }

        // Resolved now, so that it counts from the first request.
        var monitor = app.ApplicationServices.GetRequiredService<LoadMonitor>();
        app.MapWhen(context => context.Connection.LocalPort == port, management =>
        {
            management.Use((context, next) =>
            {
                context.Features.Get<IHttpMetricsTagsFeature>()?.MetricsDisabled = true;
                return next(context);
            });
            management.UseOpenTelemetryPrometheusScrapingEndpoint("/metrics");
            management.Map("/health/load", load => load.Run(context => LoadHealth.RespondAsync(context, monitor)));
            management.Run(context =>
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return Task.CompletedTask;
            });
        });

        // Every other request's figures say which app sent it.
        return app.Use((context, next) =>
        {
            context.Features.Get<IHttpMetricsTagsFeature>()?.Tags.Add(new(ClientTag, ClientOf(context.Request)));
            return next(context);
        });
    }

    /// <summary>
    /// Which app sent a request: the Android app (<c>android</c>), whose User-Agent names it, widgets and price alerts
    /// included; a page of the web app (<c>web</c>), whose script's calls say <c>Sec-Fetch-Mode</c> <c>cors</c> or
    /// <c>same-origin</c>; or anything else (<c>other</c>): monitors, scripts, crawlers, an API address opened in a tab.
    /// </summary>
    public static string ClientOf(HttpRequest request) =>
        request.Headers.UserAgent.ToString().StartsWith("Essence-Android/", StringComparison.Ordinal) ? AndroidClient
        : request.Headers["Sec-Fetch-Mode"].ToString() is "cors" or "same-origin" ? WebClient
        : OtherClient;
}
