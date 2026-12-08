using Essence.UI.App;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace Essence.UI.Services;

/// <summary>The page's colors: the device's theme, light or dark, or one chosen in Settings that overrides it.</summary>
public enum ColorTheme
{
    System,
    Light,
    Dark,
}

/// <summary>
/// The theme chosen in Settings → App → Appearance, kept through <see cref="IPreferenceStore"/>. essenceTheme.js applies it
/// to the page (<c>data-theme</c> on the document, which essence.css and the map follow), and keeps a copy of its own to
/// apply before the page first paints. The Android app hears of it too (<see cref="IAppHost.ThemeChanged"/>): its own
/// screens and the system bars follow it.
/// </summary>
public sealed class ThemeSetting(IPreferenceStore preferences, IJSRuntime js, IServiceProvider services)
{
    public const string StorageKey = "essence.theme";

    private Task? _loading;

    /// <summary>Raised after the theme changes, including the saved one coming in.</summary>
    public event Action? Changed;

    /// <summary>The theme chosen; <see cref="ColorTheme.System"/> until one is, and until <see cref="LoadAsync"/> is done.</summary>
    public ColorTheme Current { get; private set; }

    /// <summary>
    /// Reads the saved theme once, and applies it to the page: the host page's own copy may be missing or stale (the Android
    /// app keeps the choice in its preferences, the WebView's storage only follows).
    /// </summary>
    public Task LoadAsync() => _loading ??= LoadNowAsync();

    private async Task LoadNowAsync()
    {
        Current = Parse(await preferences.GetAsync(StorageKey));
        Changed?.Invoke();
        await ApplyAsync();
    }

    public async Task SetAsync(ColorTheme theme)
    {
        await LoadAsync();
        if (theme == Current)
        {
            return;
        }

        Current = theme;
        await preferences.SetAsync(StorageKey, Format(theme));
        Changed?.Invoke();
        await ApplyAsync();
    }

    private async Task ApplyAsync()
    {
        services.GetService<IAppHost>()?.ThemeChanged(Current);
        try
        {
            await js.InvokeVoidAsync("essenceTheme.set", Format(Current));
        }
        catch (JSException)
        {
            // A host page without essenceTheme.js (one cached from before it): it follows the device.
        }
        catch (JSDisconnectedException)
        {
            // The page is going away.
        }
    }

    /// <summary>The theme as saved: <c>light</c>, <c>dark</c>, and anything else (<c>system</c>) follows the device.</summary>
    public static ColorTheme Parse(string? value) => value switch
    {
        "light" => ColorTheme.Light,
        "dark" => ColorTheme.Dark,
        _ => ColorTheme.System,
    };

    public static string Format(ColorTheme theme) => theme switch
    {
        ColorTheme.Light => "light",
        ColorTheme.Dark => "dark",
        _ => "system",
    };
}
