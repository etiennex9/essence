using System.Diagnostics.Metrics;

namespace Essence.Api;

/// <summary>What <c>/health/load</c> holds the API to (<c>Health:Load:*</c>). A limit of 0 turns its rule off.</summary>
/// <param name="Window">The last minutes judged (<c>WindowMinutes</c>, 5, from 1 to 60).</param>
/// <param name="MinRequests">Fewer requests than this in the window (<c>MinRequests</c>, 30) are never judged: a few slow ones while it's quiet aren't a load.</param>
/// <param name="MaxP95Milliseconds">Slow when 1 request in 20 took longer than this (<c>MaxP95Milliseconds</c>, 1000).</param>
/// <param name="MaxServerErrorPercent">Failing when more requests than this share ended in a server error (<c>MaxServerErrorPercent</c>, 5).</param>
/// <param name="MaxRejectedPercent">Turning people away when more requests than this share got a 429 (<c>MaxRejectedPercent</c>, 5).</param>
public sealed record LoadHealthSettings(
    TimeSpan Window, int MinRequests, double MaxP95Milliseconds, double MaxServerErrorPercent, double MaxRejectedPercent)
{
    public const string SectionName = "Health:Load";

    public static LoadHealthSettings Default { get; } = new(TimeSpan.FromMinutes(5), 30, 1000, 5, 5);

    public static LoadHealthSettings From(IConfiguration configuration)
    {
        var section = configuration.GetSection(SectionName);
        return new LoadHealthSettings(
            TimeSpan.FromMinutes(Math.Clamp(section.GetValue("WindowMinutes", 5), 1, 60)),
            Math.Max(1, section.GetValue("MinRequests", Default.MinRequests)),
            Math.Max(0, section.GetValue("MaxP95Milliseconds", Default.MaxP95Milliseconds)),
            Math.Max(0, section.GetValue("MaxServerErrorPercent", Default.MaxServerErrorPercent)),
            Math.Max(0, section.GetValue("MaxRejectedPercent", Default.MaxRejectedPercent)));
    }
}

/// <summary>What <see cref="LoadMonitor"/> reads of the process, apart so that a test can give its own.</summary>
public sealed record LoadProbes(
    Func<TimeSpan> CpuTime,
    Func<int> CpuCount,
    Func<long> ThreadPoolQueue,
    Func<int> ThreadPoolThreads,
    Func<long> WorkingSet,
    Func<long> GcHeap)
{
    public static LoadProbes Process { get; } = new(
        () => Environment.CpuUsage.TotalTime,
        () => Environment.ProcessorCount,
        () => ThreadPool.PendingWorkItemCount,
        () => ThreadPool.ThreadCount,
        () => Environment.WorkingSet,
        () => GC.GetTotalMemory(false));
}

/// <summary><c>/health/load</c>'s answer: the last <see cref="WindowMinutes"/> minutes, and whether they were fine.</summary>
/// <param name="Status"><c>ok</c> (200), or <c>failing</c> (503) with its <paramref name="Reasons"/>.</param>
/// <param name="Reasons"><c>slow</c>, <c>server errors</c>, <c>rate limited</c>: the rules broken, in that order.</param>
/// <param name="WindowMinutes">The minutes the figures cover: the window, or less since the API started.</param>
/// <param name="Requests">Requests answered in them, monitors' left out.</param>
/// <param name="P50Milliseconds">How long half the requests took at most; null without any. Estimated from buckets, as Prometheus does.</param>
/// <param name="P95Milliseconds">How long 19 requests in 20 took at most.</param>
/// <param name="P99Milliseconds">How long 99 requests in 100 took at most.</param>
/// <param name="ServerErrorPercent">The share that ended in a server error: a 5xx but 503, which is the API saying routing or the address search isn't ready.</param>
/// <param name="RejectedPercent">The share turned away by a rate limit (429).</param>
/// <param name="CpuPercent">The API's CPU use over the window, out of the <paramref name="CpuCount"/> CPUs it may use; null right after it started.</param>
/// <param name="ThreadPoolQueue">Work waiting for a thread now: above a few, requests wait for one (thread pool starvation).</param>
/// <param name="ThreadPoolQueueMax">The most seen waiting in the window, looked at every 10 seconds.</param>
public sealed record LoadReport(
    string Status,
    IReadOnlyList<string> Reasons,
    DateTimeOffset CheckedAt,
    double WindowMinutes,
    long Requests,
    double RequestsPerMinute,
    double? P50Milliseconds,
    double? P95Milliseconds,
    double? P99Milliseconds,
    double ServerErrorPercent,
    double RejectedPercent,
    double? CpuPercent,
    int CpuCount,
    double WorkingSetMegabytes,
    double GcHeapMegabytes,
    long ThreadPoolQueue,
    long ThreadPoolQueueMax,
    int ThreadPoolThreads);

/// <summary>
/// The API's last few minutes (<see cref="LoadHealthSettings.Window"/>, 5), in memory, for <c>/health/load</c>: every
/// request's duration and status as ASP.NET Core reports it (<c>http.server.request.duration</c>, the figure
/// <c>/metrics</c> exports, so both agree), in 10-second slots, and every 10 seconds the process's CPU time and thread
/// pool's queue. Fails (<see cref="Report"/>) when the requests were slow, failed, or were turned away; how much CPU and
/// memory it took is said, not judged: it's how users fare that alerts, and the dashboard that says why.
/// </summary>
public sealed class LoadMonitor : IDisposable
{
    public const string OkStatus = "ok";

    public const string FailingStatus = "failing";

    public const string SlowReason = "slow";

    public const string ServerErrorsReason = "server errors";

    public const string RateLimitedReason = "rate limited";

    public static readonly TimeSpan SlotLength = TimeSpan.FromSeconds(10);

    /// <summary>The upper bounds of the duration buckets, in seconds: ASP.NET Core's own for <c>http.server.request.duration</c>.</summary>
    private static readonly double[] Bounds = [0.005, 0.01, 0.025, 0.05, 0.075, 0.1, 0.25, 0.5, 0.75, 1, 2.5, 5, 7.5, 10];

    private readonly TimeProvider _time;
    private readonly LoadHealthSettings _settings;
    private readonly LoadProbes _probes;
    private readonly Slot[] _slots;
    private readonly DateTimeOffset _startedAt;
    private readonly Lock _lock = new();
    private readonly ITimer _sampler;
    private readonly MeterListener? _listener;

    /// <param name="meters">The host's, whose requests it counts; none in a test, which gives them to <see cref="Record"/>.</param>
    public LoadMonitor(TimeProvider time, LoadHealthSettings settings, LoadProbes probes, IMeterFactory? meters = null)
    {
        _time = time;
        _settings = settings;
        _probes = probes;
        _slots = new Slot[(int)Math.Ceiling(settings.Window / SlotLength)];
        for (var i = 0; i < _slots.Length; i++)
        {
            _slots[i] = new Slot();
        }

        _startedAt = time.GetUtcNow();
        Sample();
        _sampler = time.CreateTimer(_ => Sample(), null, SlotLength, SlotLength);

        if (meters is not null)
        {
            _listener = new MeterListener
            {
                // Only this host's: another one in the same process (a test's) has a meter of the same name.
                InstrumentPublished = (instrument, listener) =>
                {
                    if (instrument is { Name: "http.server.request.duration", Meter.Name: "Microsoft.AspNetCore.Hosting" }
                        && ReferenceEquals(instrument.Meter.Scope, meters))
                    {
                        listener.EnableMeasurementEvents(instrument, this);
                    }
                },
            };
            _listener.SetMeasurementEventCallback<double>(static (_, seconds, tags, state) =>
            {
                foreach (var tag in tags)
                {
                    if (tag is { Key: "http.response.status_code", Value: int status })
                    {
                        ((LoadMonitor)state!).Record(seconds, status);
                        return;
                    }
                }
            });
            _listener.Start();
        }
    }

    /// <summary>A request answered with <paramref name="status"/> in <paramref name="seconds"/>.</summary>
    public void Record(double seconds, int status)
    {
        var bucket = Array.BinarySearch(Bounds, seconds);
        bucket = bucket < 0 ? ~bucket : bucket;
        lock (_lock)
        {
            var slot = SlotAt(_time.GetUtcNow());
            slot.Requests++;
            if (status == StatusCodes.Status429TooManyRequests)
            {
                slot.Rejected++;
            }
            else if (status >= 500 && status != StatusCodes.Status503ServiceUnavailable)
            {
                slot.ServerErrors++;
            }

            slot.Buckets[bucket]++;
        }
    }

    /// <summary>The window's figures, and whether they're fine.</summary>
    public LoadReport Report()
    {
        var now = _time.GetUtcNow();
        var cpuNow = _probes.CpuTime();
        var queueNow = _probes.ThreadPoolQueue();
        long requests = 0, serverErrors = 0, rejected = 0, queueMax = queueNow;
        var buckets = new long[Bounds.Length + 1];
        (DateTimeOffset At, TimeSpan Cpu)? cpuFrom = null;
        lock (_lock)
        {
            var current = IndexOf(now);
            foreach (var slot in _slots.Where(s => s.Index > current - _slots.Length && s.Index <= current))
            {
                requests += slot.Requests;
                serverErrors += slot.ServerErrors;
                rejected += slot.Rejected;
                queueMax = Math.Max(queueMax, slot.ThreadPoolQueueMax);
                for (var i = 0; i < buckets.Length; i++)
                {
                    buckets[i] += slot.Buckets[i];
                }

                if (slot.CpuSample is { } sample && (cpuFrom is null || sample.At < cpuFrom.Value.At))
                {
                    cpuFrom = sample;
                }
            }
        }

        var covered = TimeSpan.FromTicks(Math.Clamp((now - _startedAt).Ticks, SlotLength.Ticks, _settings.Window.Ticks));
        var cpuCount = Math.Max(1, _probes.CpuCount());
        double? cpuPercent = cpuFrom is { } from && now - from.At >= TimeSpan.FromSeconds(1)
            ? Round(100 * (cpuNow - from.Cpu) / ((now - from.At) * cpuCount))
            : null;
        var p95 = Quantile(buckets, 0.95);
        var serverErrorPercent = Percent(serverErrors, requests);
        var rejectedPercent = Percent(rejected, requests);

        List<string> reasons = [];
        if (requests >= _settings.MinRequests)
        {
            if (_settings.MaxP95Milliseconds > 0 && p95 > _settings.MaxP95Milliseconds)
            {
                reasons.Add(SlowReason);
            }

            if (_settings.MaxServerErrorPercent > 0 && serverErrorPercent > _settings.MaxServerErrorPercent)
            {
                reasons.Add(ServerErrorsReason);
            }

            if (_settings.MaxRejectedPercent > 0 && rejectedPercent > _settings.MaxRejectedPercent)
            {
                reasons.Add(RateLimitedReason);
            }
        }

        return new LoadReport(
            reasons.Count == 0 ? OkStatus : FailingStatus,
            reasons,
            now,
            Round(covered.TotalMinutes),
            requests,
            Round(requests / covered.TotalMinutes),
            Quantile(buckets, 0.5),
            p95,
            Quantile(buckets, 0.99),
            serverErrorPercent,
            rejectedPercent,
            cpuPercent,
            cpuCount,
            Megabytes(_probes.WorkingSet()),
            Megabytes(_probes.GcHeap()),
            queueNow,
            queueMax,
            _probes.ThreadPoolThreads());
    }

    public void Dispose()
    {
        _listener?.Dispose();
        _sampler.Dispose();
    }

    /// <summary>
    /// The duration that a share <paramref name="q"/> of the requests took at most, in milliseconds, read from the buckets
    /// as Prometheus's <c>histogram_quantile</c> reads them: along the bucket it falls in, and the last bound past them.
    /// </summary>
    public static double? Quantile(IReadOnlyList<long> buckets, double q)
    {
        var total = buckets.Sum();
        if (total == 0)
        {
            return null;
        }

        var rank = q * total;
        long below = 0;
        for (var i = 0; i < buckets.Count; i++)
        {
            if (buckets[i] > 0 && below + buckets[i] >= rank)
            {
                if (i == Bounds.Length)
                {
                    return Round(Bounds[^1] * 1000);
                }

                var lower = i == 0 ? 0 : Bounds[i - 1];
                return Round(1000 * (lower + (Bounds[i] - lower) * (rank - below) / buckets[i]));
            }

            below += buckets[i];
        }

        return Round(Bounds[^1] * 1000);
    }

    /// <summary>Every 10 seconds: the CPU time used so far, once per slot, and the thread pool's queue.</summary>
    private void Sample()
    {
        var now = _time.GetUtcNow();
        var cpu = _probes.CpuTime();
        var queue = _probes.ThreadPoolQueue();
        lock (_lock)
        {
            var slot = SlotAt(now);
            slot.CpuSample ??= (now, cpu);
            slot.ThreadPoolQueueMax = Math.Max(slot.ThreadPoolQueueMax, queue);
        }
    }

    private static long IndexOf(DateTimeOffset at) => at.UtcTicks / SlotLength.Ticks;

    /// <summary>The slot of the moment, emptied first when it last held an older one. Under the lock.</summary>
    private Slot SlotAt(DateTimeOffset at)
    {
        var index = IndexOf(at);
        var slot = _slots[(int)(index % _slots.Length)];
        if (slot.Index != index)
        {
            slot.Reset(index);
        }

        return slot;
    }

    private static double Percent(long part, long total) => total == 0 ? 0 : Round(100.0 * part / total);

    private static double Megabytes(long bytes) => Round(bytes / 1024.0 / 1024.0);

    private static double Round(double value) => Math.Round(value, 1);

    private sealed class Slot
    {
        public long Index { get; private set; } = long.MinValue;

        public long Requests { get; set; }

        public long ServerErrors { get; set; }

        public long Rejected { get; set; }

        public long[] Buckets { get; } = new long[Bounds.Length + 1];

        public (DateTimeOffset At, TimeSpan Cpu)? CpuSample { get; set; }

        public long ThreadPoolQueueMax { get; set; }

        public void Reset(long index)
        {
            Index = index;
            Requests = ServerErrors = Rejected = ThreadPoolQueueMax = 0;
            Array.Clear(Buckets);
            CpuSample = null;
        }
    }
}

/// <summary>
/// <c>/health/load</c>, on the metrics port only (<see cref="LoadMetrics"/>), for a monitor such as Uptime Kuma
/// (docs/alerts.md): <see cref="LoadMonitor.Report"/>, 200 when it's <c>ok</c>, 503 when it's <c>failing</c>; HEAD gives the
/// status alone.
/// </summary>
public static class LoadHealth
{
    public static Task RespondAsync(HttpContext context, LoadMonitor monitor)
    {
        var head = HttpMethods.IsHead(context.Request.Method);
        if (!head && !HttpMethods.IsGet(context.Request.Method))
        {
            context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
            return Task.CompletedTask;
        }

        var report = monitor.Report();
        context.Response.Headers.CacheControl = "no-store";
        context.Response.StatusCode = report.Status == LoadMonitor.OkStatus
            ? StatusCodes.Status200OK
            : StatusCodes.Status503ServiceUnavailable;
        return head ? Task.CompletedTask : context.Response.WriteAsJsonAsync(report);
    }
}
