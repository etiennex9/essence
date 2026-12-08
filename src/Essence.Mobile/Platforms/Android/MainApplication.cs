using Android.App;
using Android.Runtime;

namespace Essence.Mobile;

#if DEBUG
// Debug builds may talk http to the local API (adb reverse, or the emulator's 10.0.2.2); release builds only https.
[Application(NetworkSecurityConfig = "@xml/network_security_config")]
#else
[Application]
#endif
public class MainApplication(IntPtr handle, JniHandleOwnership ownership) : MauiApplication(handle, ownership)
{
    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();

    public override void OnCreate()
    {
        base.OnCreate();
        // Before any activity starts: an update found in the background installs only while none shows.
        RegisterActivityLifecycleCallbacks(Updates.AppForeground.Instance);
    }

    /// <summary>
    /// The device turning light or dark with no activity to hear it: as the app starts, or in the background, its activity
    /// gone but the process kept by a widget or a job. MAUI reads the device's theme again only when an activity hears of
    /// the change, so the next activity, born in the new theme, would get the native page and the system bars of the old
    /// one (App's RequestedThemeChanged, <see cref="SystemBars"/>). With an activity, this and its own notice agree. The
    /// page hears it here too (<see cref="MainPage.ShowDeviceTheme"/>).
    /// </summary>
    public override void OnConfigurationChanged(Android.Content.Res.Configuration newConfig)
    {
        base.OnConfigurationChanged(newConfig);
        IPlatformApplication.Current?.Application?.ThemeChanged();
        MainPage.Current?.ShowDeviceTheme();
    }
}
