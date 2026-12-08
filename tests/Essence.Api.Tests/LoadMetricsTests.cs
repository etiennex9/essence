using System.Net;
using System.Net.Http.Json;
using Essence.Ranking;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Essence.Api.Tests;

/// <summary>
/// How the API behaves under load (docs/monitoring.md): <see cref="LoadMonitor"/>'s window and its verdicts from requests
/// given, and the metrics port: <c>/metrics</c> and <c>/health/load</c> there only, nothing else answered there, the monitors'
/// requests left out of the figures, each request's app, and the port turned off.
/// </summary>
public sealed class LoadMetricsTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 7, 18, 0, 3, TimeSpan.Zero);

    private const int MetricsPort = 9464;

    // ---- LoadMonitor ----

    [Fact]
    public void A_few_slow_requests_while_it_s_quiet_aren_t_judged()
    {
        var (monitor, _) = Monitor();
        for (var i = 0; i < 29; i++)
        {
            monitor.Record(3, StatusCodes.Status500InternalServerError);
        }

        var report = monitor.Report();

        Assert.Equal("ok", report.Status);
        Assert.Empty(report.Reasons);
        Assert.Equal(29, report.Requests);
        Assert.Equal(100, report.ServerErrorPercent);
    }

    [Fact]
    public void Fast_requests_are_fine_with_their_percentiles_read_as_Prometheus_reads_them()
    {
        var (monitor, _) = Monitor();
        for (var i = 0; i < 100; i++)
        {
            // Half under 5 ms, half between 25 and 50 ms.
            monitor.Record(i < 50 ? 0.002 : 0.03, StatusCodes.Status200OK);
        }

        var report = monitor.Report();

        Assert.Equal("ok", report.Status);
        Assert.Equal(5, report.P50Milliseconds);
        // 95 of 100: the 45th of the 50 in (25 ms, 50 ms], along that bucket.
        Assert.Equal(47.5, report.P95Milliseconds);
        Assert.Equal(49.5, report.P99Milliseconds);
    }

    [Fact]
    public void One_request_in_twenty_over_a_second_is_slow()
    {
        var (monitor, _) = Monitor();
        for (var i = 0; i < 100; i++)
        {
            monitor.Record(i < 90 ? 0.02 : 2, StatusCodes.Status200OK);
        }

        var report = monitor.Report();

        Assert.Equal("failing", report.Status);
        Assert.Equal(["slow"], report.Reasons);
        Assert.True(report.P95Milliseconds > 1000, $"p95 {report.P95Milliseconds}");
    }

    [Fact]
    public void Server_errors_fail_it_but_not_the_503s_of_routing_or_the_address_search_not_ready()
    {
        var (monitor, _) = Monitor();
        for (var i = 0; i < 100; i++)
        {
            monitor.Record(0.01, i < 50 ? StatusCodes.Status503ServiceUnavailable : StatusCodes.Status200OK);
        }

        Assert.Equal("ok", monitor.Report().Status);

        for (var i = 0; i < 4; i++)
        {
            monitor.Record(0.01, StatusCodes.Status500InternalServerError);
            monitor.Record(0.01, StatusCodes.Status502BadGateway);
        }

        var report = monitor.Report();
        Assert.Equal("failing", report.Status);
        Assert.Equal(["server errors"], report.Reasons);
        Assert.Equal(7.4, report.ServerErrorPercent);
    }

    [Fact]
    public void Turning_away_more_than_5_percent_with_429s_fails_it_and_every_reason_is_given()
    {
        var (monitor, _) = Monitor();
        for (var i = 0; i < 100; i++)
        {
            monitor.Record(
                i < 10 ? 3 : 0.01,
                i < 10 ? StatusCodes.Status500InternalServerError : i < 20 ? StatusCodes.Status429TooManyRequests : StatusCodes.Status200OK);
        }

        var report = monitor.Report();

        Assert.Equal("failing", report.Status);
        Assert.Equal(["slow", "server errors", "rate limited"], report.Reasons);
        Assert.Equal(10, report.RejectedPercent);
    }

    [Fact]
    public void Requests_older_than_the_window_are_forgotten_and_it_clears()
    {
        var (monitor, time) = Monitor();
        for (var i = 0; i < 100; i++)
        {
            monitor.Record(2, StatusCodes.Status200OK);
        }

        time.Advance(TimeSpan.FromMinutes(4.5));
        Assert.Equal("failing", monitor.Report().Status);

        time.Advance(TimeSpan.FromSeconds(40));
        var report = monitor.Report();
        Assert.Equal("ok", report.Status);
        Assert.Equal(0, report.Requests);
        Assert.Null(report.P95Milliseconds);
        Assert.Equal(5, report.WindowMinutes);
    }

    [Fact]
    public void The_rate_counts_the_time_since_it_started_until_the_window_is_full()
    {
        var (monitor, time) = Monitor();
        time.Advance(TimeSpan.FromSeconds(30));
        for (var i = 0; i < 30; i++)
        {
            monitor.Record(0.01, StatusCodes.Status200OK);
        }

        var early = monitor.Report();
        Assert.Equal(0.5, early.WindowMinutes);
        Assert.Equal(60, early.RequestsPerMinute);

        time.Advance(TimeSpan.FromMinutes(4.5));
        var full = monitor.Report();
        Assert.Equal(5, full.WindowMinutes);
        Assert.Equal(6, full.RequestsPerMinute);
    }

    [Fact]
    public void Cpu_use_is_over_the_window_out_of_the_cpus_it_may_use_and_the_queue_s_peak_is_kept()
    {
        var cpu = TimeSpan.Zero;
        long queue = 0;
        var probes = Probes(cpuTime: () => cpu, cpuCount: 4, queue: () => queue);
        var (monitor, time) = Monitor(probes: probes);
        Assert.Null(monitor.Report().CpuPercent);

        // 1.2 s of CPU every 10 s on 4 CPUs: 3 %, then 12 % once the first minutes have left the window.
        for (var i = 0; i < 30; i++)
        {
            cpu += TimeSpan.FromSeconds(1.2);
            queue = i == 5 ? 40 : 0;
            time.Advance(LoadMonitor.SlotLength);
        }

        var report = monitor.Report();
        Assert.Equal(3, report.CpuPercent);
        Assert.Equal(4, report.CpuCount);
        Assert.Equal(0, report.ThreadPoolQueue);
        Assert.Equal(40, report.ThreadPoolQueueMax);

        for (var i = 0; i < 30; i++)
        {
            cpu += TimeSpan.FromSeconds(4.8);
            time.Advance(LoadMonitor.SlotLength);
        }

        report = monitor.Report();
        Assert.Equal(12, report.CpuPercent);
        Assert.Equal(0, report.ThreadPoolQueueMax);
    }

    [Fact]
    public void The_process_s_memory_and_threads_are_said()
    {
        var (monitor, _) = Monitor(probes: Probes(workingSet: 300L * 1024 * 1024, gcHeap: 96L * 1024 * 1024 + 52_429, threads: 17));

        var report = monitor.Report();

        Assert.Equal(300, report.WorkingSetMegabytes);
        Assert.Equal(96.1, report.GcHeapMegabytes);
        Assert.Equal(17, report.ThreadPoolThreads);
    }

    [Fact]
    public void Quantiles_follow_histogram_quantile_up_to_the_last_bound()
    {
        // Buckets: ≤5, ≤10, ≤25, ≤50, ≤75, ≤100, ≤250, ≤500, ≤750, ≤1000, ≤2500, ≤5000, ≤7500, ≤10000 ms, and beyond.
        long[] buckets = [0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        Assert.Null(LoadMonitor.Quantile(buckets, 0.95));

        buckets[6] = 10;
        Assert.Equal(175, LoadMonitor.Quantile(buckets, 0.5));

        buckets[14] = 90;
        Assert.Equal(10_000, LoadMonitor.Quantile(buckets, 0.95));
    }

    [Fact]
    public void The_settings_are_read_with_their_bounds_and_a_limit_of_0_turns_its_rule_off()
    {
        Assert.Equal(LoadHealthSettings.Default, LoadHealthSettings.From(Configuration()));

        var settings = LoadHealthSettings.From(Configuration(
            ("Health:Load:WindowMinutes", "500"),
            ("Health:Load:MinRequests", "0"),
            ("Health:Load:MaxP95Milliseconds", "0"),
            ("Health:Load:MaxServerErrorPercent", "-3"),
            ("Health:Load:MaxRejectedPercent", "12.5")));
        Assert.Equal(new LoadHealthSettings(TimeSpan.FromHours(1), 1, 0, 0, 12.5), settings);

        var (monitor, _) = Monitor(settings);
        for (var i = 0; i < 100; i++)
        {
            monitor.Record(9, StatusCodes.Status500InternalServerError);
        }

        Assert.Equal("ok", monitor.Report().Status);
    }

    [Theory]
    [InlineData("Essence-Android/2026.12.5.1 (470001)", null, "android")]
    [InlineData("Essence-Android/2026.12.5.1 (470001)", "cors", "android")]
    [InlineData("Mozilla/5.0 (Linux; Android 15) Chrome/131.0", "cors", "web")]
    [InlineData("Mozilla/5.0 (Windows NT 10.0) Firefox/133.0", "same-origin", "web")]
    [InlineData("Mozilla/5.0 (Windows NT 10.0) Firefox/133.0", "navigate", "other")]
    [InlineData("Uptime-Kuma/2.0.0", null, "other")]
    [InlineData(null, null, "other")]
    public void Each_request_s_app_is_told_by_its_user_agent_and_fetch_mode(string? userAgent, string? fetchMode, string expected)
    {
        var context = new DefaultHttpContext();
        if (userAgent is not null)
        {
            context.Request.Headers.UserAgent = userAgent;
        }

        if (fetchMode is not null)
        {
            context.Request.Headers["Sec-Fetch-Mode"] = fetchMode;
        }

        Assert.Equal(expected, LoadMetrics.ClientOf(context.Request));
    }

    // ---- The metrics port ----

    [Fact]
    public async Task Metrics_are_on_the_metrics_port_only_with_each_request_s_route_status_and_app()
    {
        using var factory = Factory();
        var client = factory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;
        using var android = new HttpRequestMessage(HttpMethod.Get, "/client-config");
        android.Headers.UserAgent.ParseAdd("Essence-Android/2026.12.5.1 (470001)");
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(android, cancellationToken)).StatusCode);
        await WaitForRequestsAsync(client, 1);

        var onApi = await client.GetAsync("/metrics", cancellationToken);
        var metrics = await OnMetricsPort(client, HttpMethod.Get, "/metrics");

        Assert.Equal(HttpStatusCode.NotFound, onApi.StatusCode);
        Assert.Equal(HttpStatusCode.OK, metrics.StatusCode);
        var text = await metrics.Content.ReadAsStringAsync(cancellationToken);
        Assert.Contains("# TYPE http_server_request_duration_seconds histogram", text);
        Assert.Contains("http_route=\"/client-config\"", text);
        Assert.Contains("essence_client=\"android\"", text);
        Assert.Contains("http_response_status_code=\"200\"", text);
        Assert.Contains("# TYPE dotnet_process_cpu_time_seconds_total counter", text);
        Assert.Contains("# TYPE dotnet_thread_pool_queue_length gauge", text);
        Assert.Contains("# TYPE aspnetcore_rate_limiting_requests_total counter", text);
        Assert.Contains("service_name=\"essence-api\"", text);
    }

    [Fact]
    public async Task Load_health_answers_on_the_metrics_port_with_its_figures_and_HEAD_gives_the_status_alone()
    {
        using var factory = Factory();
        var client = factory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;
        for (var i = 0; i < 3; i++)
        {
            await client.GetAsync("/client-config", cancellationToken);
        }

        var report = await WaitForRequestsAsync(client, 3);
        var get = await OnMetricsPort(client, HttpMethod.Get, "/health/load");
        var head = await OnMetricsPort(client, HttpMethod.Head, "/health/load");
        var post = await OnMetricsPort(client, HttpMethod.Post, "/health/load");
        var onApi = await client.GetAsync("/health/load", cancellationToken);

        Assert.Equal("ok", report.Status);
        Assert.Equal(3, report.Requests);
        Assert.NotNull(report.P95Milliseconds);
        Assert.True(report.CpuCount >= 1);
        Assert.True(report.WorkingSetMegabytes > 0);
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        Assert.Equal("no-store", get.Headers.CacheControl?.ToString());
        var json = await get.Content.ReadAsStringAsync(cancellationToken);
        foreach (var field in (string[])["status", "reasons", "checkedAt", "windowMinutes", "requests", "requestsPerMinute",
            "p50Milliseconds", "p95Milliseconds", "p99Milliseconds", "serverErrorPercent", "rejectedPercent", "cpuPercent",
            "cpuCount", "workingSetMegabytes", "gcHeapMegabytes", "threadPoolQueue", "threadPoolQueueMax", "threadPoolThreads"])
        {
            Assert.Contains($"\"{field}\":", json);
        }

        Assert.Equal(HttpStatusCode.OK, head.StatusCode);
        Assert.Empty(await head.Content.ReadAsByteArrayAsync(cancellationToken));
        Assert.Equal(HttpStatusCode.MethodNotAllowed, post.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, onApi.StatusCode);
    }

    [Fact]
    public async Task Load_health_failing_is_a_503_with_its_reasons_and_HEAD_gives_the_503_alone()
    {
        using var factory = Factory(("Health:Load:MinRequests", "1"), ("Health:Load:MaxP95Milliseconds", "0.001"));
        var client = factory.CreateClient();
        await client.GetAsync("/client-config", TestContext.Current.CancellationToken);
        await WaitForRequestsAsync(client, 1);

        var get = await OnMetricsPort(client, HttpMethod.Get, "/health/load");
        var head = await OnMetricsPort(client, HttpMethod.Head, "/health/load");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, get.StatusCode);
        var report = await get.Content.ReadFromJsonAsync<LoadReport>(TestContext.Current.CancellationToken);
        Assert.Equal("failing", report!.Status);
        Assert.Equal(["slow"], report.Reasons);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, head.StatusCode);
        Assert.Empty(await head.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task The_metrics_port_answers_nothing_else_and_its_own_requests_are_never_counted()
    {
        using var factory = Factory();
        var client = factory.CreateClient();

        var api = await OnMetricsPort(client, HttpMethod.Get, "/client-config");
        var health = await OnMetricsPort(client, HttpMethod.Get, "/health/sources");
        for (var i = 0; i < 3; i++)
        {
            await OnMetricsPort(client, HttpMethod.Get, "/metrics");
        }

        Assert.Equal(HttpStatusCode.NotFound, api.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, health.StatusCode);
        await Task.Delay(200, TestContext.Current.CancellationToken);
        Assert.Equal(0, (await LoadAsync(client)).Requests);
    }

    [Fact]
    public async Task The_monitors_endpoints_are_left_out_of_the_figures()
    {
        using var factory = Factory();
        var client = factory.CreateClient();
        var cancellationToken = TestContext.Current.CancellationToken;

        await client.GetAsync("/alive", cancellationToken);
        await client.GetAsync("/health", cancellationToken);
        await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, "/health/sources"), cancellationToken);
        await client.GetAsync("/client-config", cancellationToken);

        var report = await WaitForRequestsAsync(client, 1);
        await Task.Delay(200, cancellationToken);
        Assert.Equal(1, (await LoadAsync(client)).Requests);
        Assert.Equal(1, report.Requests);
    }

    [Fact]
    public async Task The_port_turned_off_serves_neither()
    {
        using var factory = Factory(("Metrics:Port", "0"));
        var client = factory.CreateClient();

        Assert.Null(factory.Services.GetService<LoadMonitor>());
        Assert.Equal(HttpStatusCode.NotFound, (await OnMetricsPort(client, HttpMethod.Get, "/metrics")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await OnMetricsPort(client, HttpMethod.Get, "/health/load")).StatusCode);
    }

    [Fact]
    public async Task Neither_is_in_the_API_s_description()
    {
        using var factory = Factory();

        var document = await factory.CreateClient().GetStringAsync("/openapi/v1.json", TestContext.Current.CancellationToken);

        Assert.DoesNotContain("\"/metrics\"", document);
        Assert.DoesNotContain("\"/health/load\"", document);
    }

    // ---- Helpers ----

    private static (LoadMonitor Monitor, FakeTimeProvider Time) Monitor(LoadHealthSettings? settings = null, LoadProbes? probes = null)
    {
        var time = new FakeTimeProvider(Start);
        return (new LoadMonitor(time, settings ?? LoadHealthSettings.Default, probes ?? Probes()), time);
    }

    private static LoadProbes Probes(
        Func<TimeSpan>? cpuTime = null, int cpuCount = 2, Func<long>? queue = null, long workingSet = 0, long gcHeap = 0, int threads = 4) =>
        new(cpuTime ?? (() => TimeSpan.Zero), () => cpuCount, queue ?? (() => 0), () => threads, () => workingSet, () => gcHeap);

    private static IConfiguration Configuration(params (string Key, string Value)[] settings) =>
        new ConfigurationBuilder().AddInMemoryCollection(settings.Select(s => KeyValuePair.Create(s.Key, (string?)s.Value))).Build();

    /// <summary>The request, as if it came in on the metrics port (<see cref="ArrivesOnPort"/>).</summary>
    private static Task<HttpResponseMessage> OnMetricsPort(HttpClient client, HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Add(ArrivesOnPort.Header, MetricsPort.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static async Task<LoadReport> LoadAsync(HttpClient client)
    {
        var response = await OnMetricsPort(client, HttpMethod.Get, "/health/load");
        return (await response.Content.ReadFromJsonAsync<LoadReport>(TestContext.Current.CancellationToken))!;
    }

    /// <summary>
    /// <c>/health/load</c> once it has counted <paramref name="requests"/>: ASP.NET Core reports a request's duration as it
    /// ends, which can be just after its client has the answer.
    /// </summary>
    private static async Task<LoadReport> WaitForRequestsAsync(HttpClient client, long requests)
    {
        for (var tries = 0; ; tries++)
        {
            var report = await LoadAsync(client);
            if (report.Requests >= requests || tries == 50)
            {
                return report;
            }

            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
    }

    private static WebApplicationFactory<Program> Factory(params (string Key, string Value)[] settings) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Essence", "Host=127.0.0.1;Port=1;Database=unused;Timeout=1");
            foreach (var (key, value) in settings)
            {
                builder.UseSetting(key, value);
            }

            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IStartupFilter, ArrivesOnPort>();
                foreach (var service in (DataService[])[DataService.Routing, DataService.Geocoding])
                {
                    services.AddHttpClient(DataServiceMonitor.ClientName(service))
                        .ConfigurePrimaryHttpMessageHandler(() => new NotFoundHandler());
                }
            });
        });

    /// <summary>
    /// The test server listens on no port: a request with this header arrives on the one it names, before anything else
    /// sees it, as Kestrel would say it did.
    /// </summary>
    private sealed class ArrivesOnPort : IStartupFilter
    {
        public const string Header = "Test-Local-Port";

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, nextMiddleware) =>
            {
                if (int.TryParse(context.Request.Headers[Header], out var port))
                {
                    context.Connection.LocalPort = port;
                }

                return nextMiddleware(context);
            });
            next(app);
        };
    }

    private sealed class NotFoundHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
