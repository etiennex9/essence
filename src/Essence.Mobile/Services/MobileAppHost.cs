using System.Globalization;
using Essence.UI.App;
using Essence.UI.App.Alerts;
using Essence.UI.Resources;
using Essence.UI.Services;
using Microsoft.Extensions.Localization;

namespace Essence.Mobile.Services;

/// <summary>
/// What the app adds to Essence.UI's page (<see cref="IAppHost"/>): its version name, the server, newer builds and installing
/// them, whether the widgets follow where you are, the price alerts' notifications, and the theme.
/// </summary>
public sealed class MobileAppHost : IAppHost
{
    private readonly ServerSettings _servers;
    private readonly AppUpdateCheck _updates;
    private readonly Updates.AppUpdater _updater;
    private readonly BuildInfo _build;
    private readonly IStringLocalizer<Strings> _l;
    private int _toldTooOld;

    public MobileAppHost(
        ServerSettings servers, AppUpdateCheck updates, Updates.AppUpdater updater, BuildInfo build, AppHttpHandler http, IStringLocalizer<Strings> l)
    {
        _servers = servers;
        _updates = updates;
        _updater = updater;
        _build = build;
        _l = l;
        http.TooOld += OnTooOld;
        _updates.Changed += OnChanged;
        _updates.StateChanged += OnChanged;
        _updater.Changed += OnChanged;
    }

    // CI's builds have a version code above 1 (docs/versions.md → Android app releases); a local or pull request build has
    // 1, and version 0.0.0.
    public string? VersionName { get; } =
        long.TryParse(AppInfo.Current.BuildString, NumberStyles.Integer, CultureInfo.InvariantCulture, out var code) && code > 1
            ? AppInfo.Current.VersionString
            : null;

    public string ServerName => _servers.ServerId ?? "";

    public AppRelease? NewerRelease => _updates.Newer;

    public AppInstallState? UpdateInstall => _updater.State;

    public Task InstallUpdateAsync() => _updater.InstallAsync();

    public AppUpdateCheckState? UpdateCheck => _updates.Enabled ? _updates.State : null;

    public Task CheckForUpdateAsync() => _updates.CheckAsync(asked: true);

    public event Action? Changed;

    public WidgetFollowState? WidgetsFollow => Widgets.WidgetLocator.FollowState(Platform.AppContext);

    public Task ChangeServerAsync() => MainThread.InvokeOnMainThreadAsync(() => App.Current.OpenServerPageAsync());

    public Task OpenWidgetsFollowAsync() => MainThread.InvokeOnMainThreadAsync(() =>
    {
        if (Platform.CurrentActivity is { } activity)
        {
            activity.StartActivity(new Android.Content.Intent(activity, typeof(Widgets.WidgetLocationActivity)));
        }
    });

    public bool? NotificationsAllowed => Alerts.AlertNotifications.Allowed(Platform.AppContext);

    /// <summary>
    /// Android 13+ asks, twice at most; then, and before Android 13, its notification settings for the app open, and the app
    /// coming back says what was chosen (<see cref="OnResumed"/>).
    /// </summary>
    public Task RequestNotificationsAsync() => MainThread.InvokeOnMainThreadAsync(async () =>
    {
        var context = Platform.AppContext;
        if (!Alerts.AlertNotifications.Allowed(context) && Platform.CurrentActivity is { } activity)
        {
            if (Alerts.AlertNotifications.CanAsk(activity))
            {
                Alerts.AlertNotifications.MarkAsked();
                try
                {
                    await Permissions.RequestAsync<Permissions.PostNotifications>();
                }
                catch (PermissionException)
                {
                    Alerts.AlertNotifications.OpenSettings(activity);
                }
            }
            else
            {
                Alerts.AlertNotifications.OpenSettings(activity);
            }
        }

        Alerts.PriceAlertUpdates.Schedule(context, checkNow: true);
        OnChanged();
    });

    public void AlertsChanged()
    {
        var context = Platform.AppContext;
        var preferences = IPlatformApplication.Current!.Services.GetRequiredService<IPreferenceStore>();
        _ = Task.Run(async () =>
        {
            try
            {
                var on = (await PriceAlerts.ReadAsync(preferences)).Where(a => a.On).Select(a => a.Id).ToHashSet();
                Alerts.AlertNotifications.CancelExcept(context, on);
                Alerts.PriceAlertUpdates.Schedule(context, checkNow: true);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Android.Util.Log.Warn("Essence.Alerts", $"Changed: {ex.GetType().Name}: {ex.Message}");
            }
        });
    }

    /// <summary>The theme the page was set to: the app's own screens and the system bars follow it.</summary>
    public void ThemeChanged(ColorTheme theme) => MainThread.BeginInvokeOnMainThread(() => App.ApplyTheme(theme));

    /// <summary>
    /// The app came back: Follow may have been turned on or off, its permission or the notifications changed in Android's
    /// settings.
    /// </summary>
    public void OnResumed() => OnChanged();

    private void OnChanged() => Changed?.Invoke();

    /// <summary>The server refused this build (426): says so once while the app runs, with where to get a newer one.</summary>
    private void OnTooOld()
    {
        if (Volatile.Read(ref _toldTooOld) == 1)
        {
            return;
        }

        MainThread.BeginInvokeOnMainThread(async () =>
        {
            // Without a window (a widget's refresh), the next 426 seen with one says it.
            if (Application.Current?.Windows.FirstOrDefault()?.Page is not { } page || Interlocked.Exchange(ref _toldTooOld, 1) == 1)
            {
                return;
            }

            var releases = string.IsNullOrEmpty(_build.Repository) ? null : new Uri($"https://github.com/{_build.Repository}/releases/latest");
            if (releases is null)
            {
                await page.DisplayAlertAsync(_l["AppTooOldTitle"], _l["AppTooOldMessage"], _l["Close"]);
                return;
            }

            if (await page.DisplayAlertAsync(_l["AppTooOldTitle"], _l["AppTooOldMessage"], _l["AppUpdateDownload"], _l["AppTooOldLater"]))
            {
                await Launcher.Default.OpenAsync(releases);
            }
        });
    }
}
