using Android.App;
using Android.App.Job;
using Android.Content;
using Essence.Mobile.Services;
using AndroidLog = Android.Util.Log;
using Manifest = Android.Manifest;

// Keeps the update jobs, the widgets' 30-minute refresh (WidgetUpdates) and the price alerts' checks (PriceAlertUpdates)
// across restarts of the phone (JobInfo.SetPersisted, which throws without it).
[assembly: UsesPermission(Manifest.Permission.ReceiveBootCompleted)]

namespace Essence.Mobile.Updates;

/// <summary>
/// When the app looks for an update in the background, and installs it (<see cref="AppUpdater"/>). Looking takes a few
/// kilobytes, on any network: every hour, open or not, and soon again after a look as the app opened or came back got no
/// answer (offline, or Android not yet giving the network back to an app it kept in the background). Installing waits for
/// Wi-Fi (an APK is some 30 MB), with the battery and storage not low: as soon as a look in the background finds an update,
/// and a minute after the app leaves the screen while one is waiting. Android's JobScheduler itself, not WorkManager:
/// WorkManager runs a job that's due in the app's own process when that's still there, and from Android 15 a process kept
/// after leaving the screen has no network.
/// </summary>
public static class AppUpdates
{
    // Far above the ids WorkManager gave its own jobs, counting up from 0, which an older version may have left
    // (WidgetUpdates cancels them).
    /// <summary>Older versions' look and install, every 12 hours on Wi-Fi: replaced by <see cref="LookId"/>.</summary>
    private const int OldPeriodicId = 1_045_501;
    private const int InstallId = 1_045_502;
    private const int LookId = 1_045_503;
    private const int LookAgainId = 1_045_504;

    private static readonly TimeSpan AfterLeaving = TimeSpan.FromMinutes(1);

    /// <summary>A failed run is tried again after this, then twice as long each time (Android's backoff).</summary>
    private static readonly TimeSpan Backoff = TimeSpan.FromSeconds(30);

    /// <summary>
    /// At each start, and once the app is updated (<see cref="AppReplacedReceiver"/>): kept as it is when already scheduled,
    /// and cancelled in a build that doesn't check.
    /// </summary>
    public static void Schedule(Context context, bool enabled)
    {
        if (Scheduler(context) is not { } scheduler)
        {
            return;
        }

        scheduler.Cancel(OldPeriodicId);
        if (!enabled)
        {
            scheduler.Cancel(LookId);
            scheduler.Cancel(LookAgainId);
            scheduler.Cancel(InstallId);
            return;
        }

        if (scheduler.GetPendingJob(LookId) is null)
        {
            scheduler.Schedule(Job(context, LookId, NetworkType.Any).SetPeriodic((long)AppUpdateCheck.Every.TotalMilliseconds)!.SetPersisted(true)!.Build()!);
        }
    }

    /// <summary>
    /// A look as the app opened got no answer: another as soon as there's a network, then after the backoff until one
    /// answers.
    /// </summary>
    public static void LookSoon(Context context)
    {
        // One waiting, or running, stays.
        if (Scheduler(context) is { } scheduler && scheduler.GetPendingJob(LookAgainId) is null)
        {
            scheduler.Schedule(Job(context, LookAgainId, NetworkType.Any).Build()!);
        }
    }

    /// <summary>A look in the background found an update to download, or to install: on Wi-Fi, now.</summary>
    public static void InstallSoon(Context context) => Install(context, TimeSpan.Zero);

    /// <summary>The app left the screen with an update waiting: it installs once the app has been away a minute.</summary>
    public static void SoonAfterLeaving(Context context) => Install(context, AfterLeaving);

    internal static bool Installs(int jobId) => jobId == InstallId;

    private static void Install(Context context, TimeSpan after)
    {
        // One waiting (for Wi-Fi, say), or running, stays: it checks that the app isn't showing when it installs.
        if (Scheduler(context) is { } scheduler && scheduler.GetPendingJob(InstallId) is null)
        {
            var job = Job(context, InstallId, NetworkType.Unmetered)
                .SetRequiresBatteryNotLow(true)!
                .SetRequiresStorageNotLow(true)!
                .SetPersisted(true)!;
            if (after > TimeSpan.Zero)
            {
                job.SetMinimumLatency((long)after.TotalMilliseconds);
            }

            scheduler.Schedule(job.Build()!);
        }
    }

    private static JobScheduler? Scheduler(Context context) => context.GetSystemService(Context.JobSchedulerService) as JobScheduler;

    private static JobInfo.Builder Job(Context context, int id, NetworkType network) =>
        new JobInfo.Builder(id, new ComponentName(context, Java.Lang.Class.FromType(typeof(AppUpdateJob))))
            .SetRequiredNetworkType(network)!
            .SetBackoffCriteria((long)Backoff.TotalMilliseconds, BackoffPolicy.Exponential)!;
}

/// <summary>
/// Looks for an update, or installs it (<see cref="AppUpdates"/>). Not exported; its Java name is fixed, since Android keeps
/// the jobs by it.
/// </summary>
[Service(Name = "io.github.etiennex9.essence.updates.AppUpdateJob", Permission = "android.permission.BIND_JOB_SERVICE", Exported = false)]
public sealed class AppUpdateJob : JobService
{
    /// <summary>Android stops a job after 10 minutes.</summary>
    private static readonly TimeSpan Budget = TimeSpan.FromMinutes(9);

    private readonly Dictionary<int, CancellationTokenSource> _running = [];

    public override bool OnStartJob(JobParameters? parameters)
    {
        if (parameters is null)
        {
            return false;
        }

        var stop = new CancellationTokenSource(Budget);
        lock (_running)
        {
            _running[parameters.JobId] = stop;
        }

        _ = Task.Run(async () =>
        {
            var done = true;
            try
            {
                var services = IPlatformApplication.Current!.Services;
                var updater = services.GetRequiredService<AppUpdater>();
                // Also shows what an earlier look found, which installing goes by.
                var answered = await services.GetRequiredService<AppUpdateCheck>().CheckAsync();
                if (AppUpdates.Installs(parameters.JobId))
                {
                    done = await updater.RunInBackgroundAsync(stop.Token);
                }
                else
                {
                    done = answered;
                    if (updater.HasBackgroundWork(this))
                    {
                        AppUpdates.InstallSoon(this);
                    }
                }
            }
            catch (Exception ex)
            {
                AndroidLog.Warn("Essence.Update", $"Job: {ex.GetType().Name}: {ex.Message}");
                done = false;
            }
            finally
            {
                lock (_running)
                {
                    _running.Remove(parameters.JobId);
                }

                stop.Dispose();
            }

            // Out of time, what was downloaded stays if it was all there. A failure (no network after all, say) is tried
            // again after the backoff, a periodic look then going back to every hour; Android ignores this for a job it
            // stopped itself.
            JobFinished(parameters, wantsReschedule: !done);
        });
        return true;
    }

    /// <summary>Android stops it (Wi-Fi lost, out of time): the run ends, and Android runs it again later.</summary>
    public override bool OnStopJob(JobParameters? parameters)
    {
        if (parameters is not null)
        {
            lock (_running)
            {
                if (_running.TryGetValue(parameters.JobId, out var stop))
                {
                    stop.Cancel();
                }
            }
        }

        return true;
    }
}

/// <summary>
/// The app was just updated, in the background by itself, say: its update jobs as this version has them, without waiting
/// for it to be opened. Not exported: only Android sends it.
/// </summary>
[BroadcastReceiver(Name = "io.github.etiennex9.essence.updates.AppReplacedReceiver", Exported = false)]
[IntentFilter([Intent.ActionMyPackageReplaced])]
public sealed class AppReplacedReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is not null && intent?.Action == Intent.ActionMyPackageReplaced
            && IPlatformApplication.Current?.Services.GetService<AppUpdateCheck>() is { } check)
        {
            AppUpdates.Schedule(context, check.Enabled);
        }
    }
}
