using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Android.Widget;
using AndroidX.AppCompat.App;
using AndroidX.Core.App;
using Essence.UI.App.Widgets;
using Essence.UI.Resources;
using Essence.UI.Services;
using Microsoft.Extensions.Localization;
using Manifest = Android.Manifest;

namespace Essence.Mobile.Widgets;

/// <summary>
/// Follow where I am: the one place the app asks for "Allow all the time", after saying what it's for (Android 11+ wants it
/// asked on its own, after the location itself, and opens its settings for it). Turning it on stores the choice
/// (<see cref="WidgetLocation.FollowKey"/>); turning it off forgets it. Opened from Settings and from a widget's settings, so
/// not exported. Each visit reads the state again: the permission may have changed in Android's settings meanwhile.
/// </summary>
[Activity(
    Name = "io.github.etiennex9.essence.widgets.WidgetLocationActivity",
    Exported = false,
    Label = "@string/widget_follow_title",
    Theme = "@style/Maui.MainTheme.NoActionBar")]
public sealed class WidgetLocationActivity : AppCompatActivity
{
    private const int AskLocation = 1;
    private const int AskBackground = 2;

    private IStringLocalizer<Strings> _l = null!;
    private IPreferenceStore _preferences = null!;
    private SettingsScreen _screen = null!;
    private LinearLayout _state = null!;

    /// <summary>Turn on was pressed: back from Android's settings with the permission, Follow turns on.</summary>
    private bool _turningOn;

    /// <summary>Android answered the background request with a refusal without asking: only its settings can grant it now.</summary>
    private bool _refused;

    /// <summary>The same for the location itself (refused twice: Android no longer asks).</summary>
    private bool _locationRefused;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        AppCulture.Apply(this);
        var services = IPlatformApplication.Current!.Services;
        _l = services.GetRequiredService<IStringLocalizer<Strings>>();
        _preferences = services.GetRequiredService<IPreferenceStore>();
        _turningOn = savedInstanceState?.GetBoolean(nameof(_turningOn)) ?? false;

        _screen = new SettingsScreen(this);
        _screen.Title(_l["WidgetFollowTitle"]);
        _screen.Paragraph(_l["WidgetFollowDisclosure"], 16);
        _screen.Paragraph(_l["WidgetFollowHow"]);
        _screen.Paragraph(_l["WidgetFollowPrivacy"]);
        _state = new LinearLayout(this) { Orientation = Orientation.Vertical };
        _state.SetPadding(0, _screen.Dp(8), 0, 0);
        _screen.Content.AddView(_state);
        _screen.Show();
    }

    protected override void OnSaveInstanceState(Bundle outState)
    {
        base.OnSaveInstanceState(outState);
        outState.PutBoolean(nameof(_turningOn), _turningOn);
    }

    protected override void OnResume()
    {
        base.OnResume();
        if (_turningOn && WidgetLocator.HasBackground(this))
        {
            TurnOn();
        }

        Show();
    }

    private void Show()
    {
        _state.RemoveAllViews();
        var follow = WidgetLocator.IsFollowOn();
        var hasLocation = WidgetLocator.HasLocation(this);
        var hasBackground = WidgetLocator.HasBackground(this);
        if (follow && hasBackground)
        {
            Paragraph(_l["WidgetFollowOn"], 16, bold: true);
            Add(_screen.SecondaryButton(_l["WidgetFollowTurnOff"], TurnOff));
        }
        else if (!follow && hasBackground && OperatingSystem.IsAndroidVersionAtLeast(29))
        {
            // Off, with "Allow all the time" still granted: Android's settings take it back.
            Add(_screen.PrimaryButton(_l["WidgetFollowTurnOn"], AskForBackground));
            Add(_screen.SecondaryButton(_l["WidgetFollowOpenSettings"], OpenSettings));
        }
        else
        {
            if (follow)
            {
                Paragraph(_l["WidgetFollowPaused"], 16, bold: true);
            }

            if (!hasLocation)
            {
                Paragraph(_l["WidgetFollowStep1"]);
                Add(_screen.PrimaryButton(_l["WidgetFollowAllowLocation"], AllowLocation));
                if (_locationRefused)
                {
                    Add(_screen.SecondaryButton(_l["WidgetFollowOpenSettings"], OpenSettings));
                }
            }
            else
            {
                if (!hasBackground)
                {
                    Paragraph(_l["WidgetFollowStep2", AllTheTimeLabel()]);
                }

                Add(_screen.PrimaryButton(_l["WidgetFollowTurnOn"], AskForBackground));
                if (_refused)
                {
                    Add(_screen.SecondaryButton(_l["WidgetFollowOpenSettings"], () =>
                    {
                        _turningOn = true;
                        OpenSettings();
                    }));
                }
            }

            if (follow)
            {
                Add(_screen.SecondaryButton(_l["WidgetFollowTurnOff"], TurnOff));
            }
        }

        if (hasLocation && !WidgetLocator.HasPrecise(this))
        {
            Paragraph(_l["WidgetFollowApproximate"]);
            Add(_screen.SecondaryButton(_l["WidgetFollowOpenSettings"], OpenSettings));
        }

        if (string.Equals(Build.Manufacturer, "samsung", StringComparison.OrdinalIgnoreCase))
        {
            Paragraph(_l["WidgetFollowSamsung"]);
            Add(_screen.SecondaryButton(_l["WidgetFollowSamsungOpen"], OpenNeverSleeping));
        }

        Add(_screen.TextButton(follow && hasBackground ? _l["Close"] : _l["WidgetFollowNotNow"], Finish));
    }

    private void AllowLocation() =>
        ActivityCompat.RequestPermissions(this, [Manifest.Permission.AccessCoarseLocation, Manifest.Permission.AccessFineLocation], AskLocation);

    private void AskForBackground()
    {
        if (WidgetLocator.HasBackground(this))
        {
            TurnOn();
            Show();
            return;
        }

        // Android 11+ opens its location settings for the app; Android 10 asks with a dialog. Either way, the answer comes back
        // in OnRequestPermissionsResult, and OnResume checks again.
        _turningOn = true;
        ActivityCompat.RequestPermissions(this, [WidgetLocator.BackgroundPermission], AskBackground);
    }

    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        if (requestCode == AskLocation && !WidgetLocator.HasLocation(this))
        {
            _locationRefused = true;
        }

        if (requestCode == AskBackground && !WidgetLocator.HasBackground(this))
        {
            // Refused, or refused for good (twice): Android's settings stay the way.
            _refused = true;
            _turningOn = false;
        }

        if (_turningOn && WidgetLocator.HasBackground(this))
        {
            TurnOn();
        }

        Show();
    }

    private void TurnOn()
    {
        _turningOn = false;
        WidgetLocation.SetFollowAsync(_preferences, true).AsTask().GetAwaiter().GetResult();
        WidgetUpdates.RefreshNow(this);
    }

    /// <summary>
    /// Stops following; "Allow all the time" stays until changed in Android's settings, which Show offers. (Giving it back with
    /// revokeSelfPermissionOnKill would take effect later, when Android stops the app, and silently undo a Turn on meanwhile.)
    /// </summary>
    private void TurnOff()
    {
        WidgetLocation.SetFollowAsync(_preferences, false).AsTask().GetAwaiter().GetResult();
        WidgetTracking.Update(this, wanted: false);
        WidgetUpdates.RefreshNow(this);
        Show();
    }

    /// <summary>Android's own name for the choice, in its language ("Allow all the time"), from Android 11.</summary>
    private string AllTheTimeLabel() =>
        OperatingSystem.IsAndroidVersionAtLeast(30) && PackageManager?.BackgroundPermissionOptionLabel is { Length: > 0 } label
            ? label
            : _l["WidgetFollowAllTheTime"];

    private void OpenSettings() =>
        StartActivity(new Intent(Android.Provider.Settings.ActionApplicationDetailsSettings)
            .SetData(Android.Net.Uri.FromParts("package", PackageName, null))!);

    /// <summary>One UI's list of apps it never puts to sleep (Battery → Background usage limits), when it has one.</summary>
    private void OpenNeverSleeping()
    {
        try
        {
            StartActivity(new Intent("com.samsung.android.sm.ACTION_OPEN_CHECKABLE_LISTACTIVITY")
                .SetPackage("com.samsung.android.lool")!
                .PutExtra("activity_type", 2)!);
        }
        catch (ActivityNotFoundException)
        {
            OpenSettings();
        }
    }

    private void Paragraph(string text, float size = 15, bool bold = false) => _screen.Paragraph(text, size, bold, into: _state);

    private void Add(Android.Widget.Button button) => _screen.AddButton(button, into: _state);
}
