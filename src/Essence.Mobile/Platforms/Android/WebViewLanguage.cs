using Android.App;
using Android.Content;

namespace Essence.Mobile;

/// <summary>
/// Android's WebView starts its page process in the app's language and keeps it for as long as the app's process lives.
/// When the language changes (the phone's, or Essence's own in Settings → Apps → Essence → Language), Android recreates the
/// activity and the page's text follows (<see cref="AppCulture"/>), but what the WebView draws itself kept the old one: the
/// time pickers in Price alerts and in the hours editor said "10:00 PM" in French until the app was closed. So the app
/// restarts when its activity comes back in another language than the one its WebView started in.
/// </summary>
internal static class WebViewLanguage
{
    /// <summary>On the restart's intent: the page picks up where it was, as after the recreation it replaces.</summary>
    public const string RestartedExtra = "essence.restarted-for-language";

    /// <summary>The language the WebView started in, in this process: the first activity's, before it builds the page.</summary>
    private static string? s_started;

    /// <summary>
    /// Before the activity builds the page: restarts the app if its language changed since the WebView started (the process
    /// ends, and this doesn't return), else remembers the language the WebView is about to start in.
    /// </summary>
    public static void RestartIfChanged(Activity activity)
    {
        var language = activity.Resources?.Configuration?.Locales is { IsEmpty: false } locales ? locales.Get(0)?.ToLanguageTag() : null;
        if (language is null)
        {
            return;
        }

        s_started ??= language;
        if (language == s_started)
        {
            return;
        }

        // Android launches the new activity once this process is gone; a fresh process starts a fresh WebView.
        var restart = Intent.MakeRestartActivityTask(new ComponentName(activity, Java.Lang.Class.FromType(activity.GetType())))!;
        restart.PutExtra(RestartedExtra, true);
        activity.StartActivity(restart);
        Java.Lang.JavaSystem.Exit(0);
    }
}
