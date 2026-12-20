using Essence.UI.Services;

namespace Essence.UI.Tests;

public class ChartAveragesTests
{
    private readonly MemoryPreferences _preferences = new();

    [Fact]
    public async Task Averages_are_off_in_a_station_s_details_and_on_in_the_comparison_at_first()
    {
        var averages = new ChartAverages(_preferences);
        await averages.LoadAsync();

        Assert.False(averages.OnStation);
        Assert.True(averages.OnComparison);
    }

    [Fact]
    public async Task Both_choices_are_saved()
    {
        var averages = new ChartAverages(_preferences);
        await averages.ToggleStationAsync();
        await averages.ToggleComparisonAsync();

        var reloaded = new ChartAverages(_preferences);
        await reloaded.LoadAsync();

        Assert.True(reloaded.OnStation);
        Assert.False(reloaded.OnComparison);
    }

    [Fact]
    public async Task Turning_them_back_is_saved_too()
    {
        var averages = new ChartAverages(_preferences);
        await averages.ToggleStationAsync();
        await averages.ToggleStationAsync();
        await averages.ToggleComparisonAsync();
        await averages.ToggleComparisonAsync();

        var reloaded = new ChartAverages(_preferences);
        await reloaded.LoadAsync();

        Assert.False(reloaded.OnStation);
        Assert.True(reloaded.OnComparison);
    }

    [Fact]
    public async Task Toggling_before_loading_starts_from_what_was_saved()
    {
        await _preferences.SetAsync(ChartAverages.StationKey, "on");
        await _preferences.SetAsync(ChartAverages.ComparisonKey, "off");
        var averages = new ChartAverages(_preferences);

        await averages.ToggleStationAsync();
        await averages.ToggleComparisonAsync();

        Assert.False(averages.OnStation);
        Assert.True(averages.OnComparison);
    }

    [Fact]
    public async Task Anything_else_saved_keeps_the_defaults()
    {
        await _preferences.SetAsync(ChartAverages.StationKey, "yes");
        await _preferences.SetAsync(ChartAverages.ComparisonKey, "");
        var averages = new ChartAverages(_preferences);
        await averages.LoadAsync();

        Assert.False(averages.OnStation);
        Assert.True(averages.OnComparison);
    }
}
