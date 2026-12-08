using Essence.UI.App;
using Essence.UI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace Essence.UI.Tests;

public class ThemeSettingTests
{
    [Fact]
    public async Task Until_one_is_chosen_the_page_follows_the_device()
    {
        var page = new Page();
        var theme = new ThemeSetting(new MemoryPreferences(), page, new ServiceCollection().BuildServiceProvider());

        await theme.LoadAsync();

        Assert.Equal(ColorTheme.System, theme.Current);
        Assert.Equal(["system"], page.Applied);
    }

    [Fact]
    public async Task The_saved_theme_is_applied_to_the_page_and_the_app_as_it_starts()
    {
        var preferences = new MemoryPreferences();
        await preferences.SetAsync(ThemeSetting.StorageKey, "dark");
        var (page, host) = (new Page(), new Host());
        var theme = new ThemeSetting(preferences, page, WithHost(host));

        await theme.LoadAsync();

        Assert.Equal(ColorTheme.Dark, theme.Current);
        Assert.Equal(["dark"], page.Applied);
        Assert.Equal([ColorTheme.Dark], host.Told);
    }

    [Fact]
    public async Task A_theme_chosen_is_kept_and_applied_at_once()
    {
        var preferences = new MemoryPreferences();
        var (page, host) = (new Page(), new Host());
        var theme = new ThemeSetting(preferences, page, WithHost(host));
        var changes = 0;
        theme.Changed += () => changes++;

        await theme.SetAsync(ColorTheme.Light);

        Assert.Equal(ColorTheme.Light, theme.Current);
        Assert.Equal("light", await preferences.GetAsync(ThemeSetting.StorageKey));
        Assert.Equal(["system", "light"], page.Applied);
        Assert.Equal([ColorTheme.System, ColorTheme.Light], host.Told);
        Assert.Equal(2, changes);

        // Back to the device's: saved as such, not forgotten, so it isn't taken for "never chosen".
        await theme.SetAsync(ColorTheme.System);
        Assert.Equal("system", await preferences.GetAsync(ThemeSetting.StorageKey));
        Assert.Equal("system", page.Applied[^1]);
    }

    [Fact]
    public async Task The_same_theme_again_changes_nothing()
    {
        var preferences = new MemoryPreferences();
        await preferences.SetAsync(ThemeSetting.StorageKey, "dark");
        var page = new Page();
        var theme = new ThemeSetting(preferences, page, new ServiceCollection().BuildServiceProvider());

        await theme.SetAsync(ColorTheme.Dark);

        Assert.Equal(["dark"], page.Applied);
    }

    [Fact]
    public async Task A_host_page_without_the_theme_script_still_works()
    {
        var theme = new ThemeSetting(new MemoryPreferences(), new Page(missing: true), new ServiceCollection().BuildServiceProvider());

        await theme.SetAsync(ColorTheme.Dark);

        Assert.Equal(ColorTheme.Dark, theme.Current);
    }

    [Theory]
    [InlineData("light", ColorTheme.Light)]
    [InlineData("dark", ColorTheme.Dark)]
    [InlineData("system", ColorTheme.System)]
    [InlineData("Dark", ColorTheme.System)]
    [InlineData("", ColorTheme.System)]
    [InlineData(null, ColorTheme.System)]
    public void Anything_but_light_or_dark_follows_the_device(string? saved, ColorTheme expected)
    {
        Assert.Equal(expected, ThemeSetting.Parse(saved));
    }

    [Theory]
    [InlineData(ColorTheme.System)]
    [InlineData(ColorTheme.Light)]
    [InlineData(ColorTheme.Dark)]
    public void Each_theme_reads_back_as_saved(ColorTheme theme)
    {
        Assert.Equal(theme, ThemeSetting.Parse(ThemeSetting.Format(theme)));
    }

    private static ServiceProvider WithHost(IAppHost host) => new ServiceCollection().AddSingleton(host).BuildServiceProvider();

    /// <summary>essenceTheme.js: what it was told to apply; or, missing, the error a page without it gives.</summary>
    private sealed class Page(bool missing = false) : IJSRuntime
    {
        public List<string> Applied { get; } = [];

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
        {
            if (missing)
            {
                throw new JSException("Could not find 'essenceTheme.set' ('essenceTheme' was undefined).");
            }

            Assert.Equal("essenceTheme.set", identifier);
            Applied.Add((string)args![0]!);
            return ValueTask.FromResult(default(TValue)!);
        }

        public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) =>
            InvokeAsync<TValue>(identifier, args);
    }

    private sealed class Host : IAppHost
    {
        public List<ColorTheme> Told { get; } = [];

        public string? VersionName => null;

        public string ServerName => "example.com";

        public AppRelease? NewerRelease => null;

        public AppInstallState? UpdateInstall => null;

        public AppUpdateCheckState? UpdateCheck => null;

        public WidgetFollowState? WidgetsFollow => null;

        public bool? NotificationsAllowed => null;

        public event Action? Changed
        {
            add { }
            remove { }
        }

        public Task InstallUpdateAsync() => Task.CompletedTask;

        public Task CheckForUpdateAsync() => Task.CompletedTask;

        public Task ChangeServerAsync() => Task.CompletedTask;

        public Task OpenWidgetsFollowAsync() => Task.CompletedTask;

        public Task RequestNotificationsAsync() => Task.CompletedTask;

        public void AlertsChanged()
        {
        }

        public void ThemeChanged(ColorTheme theme) => Told.Add(theme);
    }
}
