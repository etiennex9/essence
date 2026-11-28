using Android.App;
using Android.App.Job;
using Android.Content;
using AndroidX.Core.App;
using Essence.Mobile.Services;
using Essence.UI.App;
using Essence.UI.App.Alerts;
using Essence.UI.Resources;
using Essence.UI.Services;
using Microsoft.Extensions.Localization;
using AndroidLog = Android.Util.Log;

namespace Essence.Mobile.Alerts;

/// <summary>
/// When the price alerts are checked (<see cref="AlertChecks"/>): every 30 minutes while one is on, notifications are
/// allowed and a server is chosen, and soon after the page changes them (<see cref="UI.App.IAppHost.AlertsChanged"/>) or
/// the server changes. Each check is one job, run when there's a network. Android's JobScheduler itself, as for the
/// widgets (<see cref="Widgets.WidgetUpdates"/>), not WorkManager, and on its own: with widgets placed or not.
/// </summary>
public static class PriceAlertUpdates
{
    // Beside the widgets' jobs.
    private const int PeriodicId = 1_045_701;
    private const int NowId = 1_045_702;
    private static readonly TimeSpan Every = TimeSpan.FromMinutes(30);

    /// <summary>
    /// As the app starts and comes back, and after a change: kept as it is when already scheduled, and cancelled when
    /// there's nothing to check or no way to tell. <paramref name="checkNow"/> checks soon too, replacing a check soon
    /// that's waiting for the network or running. A 30-minute check running finishes, and posts only for the alerts as they
    /// are when it ends, on the server it began with (<see cref="PriceAlertJob"/>).
    /// </summary>
    public static void Schedule(Context context, bool checkNow = false)
    {
        if (Scheduler(context) is not { } scheduler)
        {
            return;
        }

        if (!Wanted(context))
        {
            scheduler.Cancel(PeriodicId);
            scheduler.Cancel(NowId);
            return;
        }

        if (scheduler.GetPendingJob(PeriodicId) is null)
        {
            scheduler.Schedule(Job(context, PeriodicId).SetPeriodic((long)Every.TotalMilliseconds)!.SetPersisted(true)!.Build()!);
        }

        if (checkNow)
        {
            scheduler.Schedule(Job(context, NowId).Build()!);
        }
    }

    /// <summary>Another server: what the alerts posted named the old one's stations, and what they told is the old one's.</summary>
    public static void ServerChanged(Context context)
    {
        AlertNotifications.CancelAll(context);
        Schedule(context, checkNow: true);
    }

    /// <summary>A server to ask, notifications allowed, and an alert on.</summary>
    private static bool Wanted(Context context)
    {
        if (IPlatformApplication.Current?.Services is not { } services || services.GetRequiredService<ServerSettings>().Current is null
            || !AlertNotifications.Allowed(context))
        {
            return false;
        }

        // The app's preferences are read at once (MauiPreferenceStore): this doesn't wait.
        var alerts = PriceAlerts.ReadAsync(services.GetRequiredService<IPreferenceStore>()).GetAwaiter().GetResult();
        return alerts.Any(a => a.On);
    }

    private static JobScheduler? Scheduler(Context context) => context.GetSystemService(Context.JobSchedulerService) as JobScheduler;

    private static JobInfo.Builder Job(Context context, int id) =>
        new JobInfo.Builder(id, new ComponentName(context, Java.Lang.Class.FromType(typeof(PriceAlertJob))))
            .SetRequiredNetworkType(NetworkType.Any)!;
}

/// <summary>
/// Checks the alerts (<see cref="PriceAlertUpdates"/>) and posts what they tell. Runs never overlap: one that a newer check
/// replaces is stopped first. Not exported; its Java name is fixed, since Android keeps the jobs by it.
/// </summary>
[Service(Name = "io.github.etiennex9.essence.alerts.PriceAlertJob", Permission = "android.permission.BIND_JOB_SERVICE", Exported = false)]
public sealed class PriceAlertJob : JobService
{
    /// <summary>A few requests of the API's 20 s each, for 5 alerts at most.</summary>
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(30);
    private static readonly SemaphoreSlim OneAtATime = new(1, 1);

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
            try
            {
                await OneAtATime.WaitAsync(stop.Token);
                try
                {
                    await CheckAsync(ApplicationContext ?? this, stop.Token);
                }
                finally
                {
                    OneAtATime.Release();
                }
            }
            catch (OperationCanceledException)
            {
                // Out of time or replaced: nothing was posted or kept; the next check asks again.
            }
            catch (Exception ex)
            {
                AndroidLog.Warn("Essence.Alerts", $"Check: {ex.GetType().Name}: {ex.Message}");
            }
            finally
            {
                lock (_running)
                {
                    // A check that replaced this one has the same id.
                    if (_running.TryGetValue(parameters.JobId, out var current) && current == stop)
                    {
                        _running.Remove(parameters.JobId);
                    }
                }

                stop.Dispose();
            }

            JobFinished(parameters, wantsReschedule: false);
        });
        return true;
    }

    /// <summary>Replaced, or stopped by Android (the network went): the run ends, and one Android stopped runs again later.</summary>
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

    private static async Task CheckAsync(Context context, CancellationToken cancellationToken)
    {
        var services = IPlatformApplication.Current!.Services;
        var servers = services.GetRequiredService<ServerSettings>();
        if (servers.Current is null || !AlertNotifications.Allowed(context))
        {
            // Notifications turned off in Android's settings, say: the checks stop until the app sees them back.
            PriceAlertUpdates.Schedule(context);
            return;
        }

        // In Android's language now, which may not be the one the process started with.
        AppCulture.Apply(context);
        var l = services.GetRequiredService<IStringLocalizer<Strings>>();

        // The server the check began with, for what it remembers too: changed meanwhile, its answers are the old one's.
        var serverId = servers.ServerId;
        var checks = new AlertChecks(
            new ServerScopedPreferences(services.GetRequiredService<MauiPreferenceStore>(), () => serverId),
            servers.CreateApiClient(), l, services.GetRequiredService<TimeProvider>());
        var notices = await checks.CheckAsync(cancellationToken);
        if (servers.ServerId != serverId)
        {
            return;
        }

        // Only for the alerts still on as they were checked: one turned off, changed or deleted meanwhile tells nothing.
        // Read again after posting, what was posted for one gone in between is taken back (AlertsChanged does it before).
        var preferences = services.GetRequiredService<IPreferenceStore>();
        var on = (await PriceAlerts.ReadAsync(preferences)).Where(a => a.On).ToDictionary(a => a.Id, a => a.Condition);
        foreach (var notice in notices.Where(n => on.GetValueOrDefault(n.AlertId) == n.Condition))
        {
            AlertNotifications.Post(context, notice, l["AlertPublic"]);
        }

        if (servers.ServerId != serverId)
        {
            AlertNotifications.CancelAll(context);
            return;
        }

        on = (await PriceAlerts.ReadAsync(preferences)).Where(a => a.On).ToDictionary(a => a.Id, a => a.Condition);
        AlertNotifications.CancelExcept(context, on.Keys.ToHashSet());
    }
}

/// <summary>
/// The alerts' notifications: one per alert (its id is the tag), on two channels, prices and rises, that Android's settings
/// turn off one by one. On the lock screen, only that there's an alert; a tap opens the station it names.
/// </summary>
internal static class AlertNotifications
{
    private const string PriceChannel = "essence.alerts.price";
    private const string RiseChannel = "essence.alerts.rise";

    /// <summary>Every alert's notification has this id, beside the widgets' location notice (7301).</summary>
    private const int NoticeId = 7401;

    /// <summary>Asked once already (Android 13+): when Android no longer shows a rationale, only its settings allow them.</summary>
    private const string AskedKey = "essence.notifications-asked";

    /// <summary>Manifest.Permission.PostNotifications, which the analyzer holds to Android 13's checks.</summary>
    private const string Permission = "android.permission.POST_NOTIFICATIONS";

    public static bool Allowed(Context context) => NotificationManagerCompat.From(context)!.AreNotificationsEnabled();

    /// <summary>
    /// Whether Android would still ask (Android 13+): never asked, or refused once. Refused twice, or before Android 13, only
    /// its settings can allow them.
    /// </summary>
    public static bool CanAsk(Activity activity) =>
        OperatingSystem.IsAndroidVersionAtLeast(33)
        && (!Preferences.Default.Get(AskedKey, false) || ActivityCompat.ShouldShowRequestPermissionRationale(activity, Permission));

    public static void MarkAsked() => Preferences.Default.Set(AskedKey, true);

    /// <summary>Android's notification settings for the app.</summary>
    public static void OpenSettings(Activity activity) =>
        activity.StartActivity(new Intent(Android.Provider.Settings.ActionAppNotificationSettings)
            .PutExtra(Android.Provider.Settings.ExtraAppPackage, activity.PackageName)!);

    public static void Post(Context context, AlertNotice notice, string publicTitle)
    {
        CreateChannels(context);
        var channel = notice.Kind == AlertKind.Rise ? RiseChannel : PriceChannel;
        var lockScreen = new NotificationCompat.Builder(context, channel)
            .SetSmallIcon(Resource.Drawable.notification_alert)!
            .SetContentTitle(publicTitle)!
            .Build()!;
        var notification = new NotificationCompat.Builder(context, channel)
            .SetSmallIcon(Resource.Drawable.notification_alert)!
            .SetContentTitle(notice.Title)!
            .SetContentText(notice.Text)!
            .SetStyle(new NotificationCompat.BigTextStyle().BigText(notice.Text))!
            .SetContentIntent(Open(context, notice.Tap))!
            .SetAutoCancel(true)!
            .SetVisibility(NotificationCompat.VisibilityPrivate)!
            .SetPublicVersion(lockScreen)!
            .Build()!;
        try
        {
            NotificationManagerCompat.From(context)!.Notify(notice.AlertId, NoticeId, notification);
        }
        catch (Java.Lang.SecurityException)
        {
            // Notifications refused since the check began.
        }
    }

    /// <summary>Takes back every alert's notification: the server changed.</summary>
    public static void CancelAll(Context context) => CancelExcept(context, new HashSet<string>());

    /// <summary>Takes back the notifications of alerts deleted or turned off.</summary>
    public static void CancelExcept(Context context, IReadOnlySet<string> alertIds)
    {
        if (context.GetSystemService(Context.NotificationService) is not NotificationManager manager)
        {
            return;
        }

        foreach (var posted in manager.GetActiveNotifications() ?? [])
        {
            if (posted.Id == NoticeId && posted.Tag is { } tag && !alertIds.Contains(tag))
            {
                manager.Cancel(tag, NoticeId);
            }
        }
    }

    /// <summary>The channels, named in Android's language now: created again, a channel only takes its new name.</summary>
    private static void CreateChannels(Context context)
    {
        if (context.GetSystemService(Context.NotificationService) is NotificationManager manager)
        {
            manager.CreateNotificationChannel(
                new NotificationChannel(PriceChannel, context.GetString(Resource.String.alerts_price_channel), NotificationImportance.Default));
            manager.CreateNotificationChannel(
                new NotificationChannel(RiseChannel, context.GetString(Resource.String.alerts_rise_channel), NotificationImportance.Default));
        }
    }

    /// <summary>Opens the app on a path of the map page (DeepLinks), as a widget's tap does: each path is its own intent.</summary>
    private static PendingIntent Open(Context context, string tap)
    {
        var intent = new Intent(context, typeof(MainActivity))
            .SetAction(Intent.ActionView)!
            .SetData(Android.Net.Uri.Parse($"{DeepLinks.Scheme}://{DeepLinks.Host}{tap}"))!
            .AddFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop | ActivityFlags.SingleTop)!;
        return PendingIntent.GetActivity(context, 0, intent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)!;
    }
}
