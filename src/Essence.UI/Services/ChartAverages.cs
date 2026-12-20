namespace Essence.UI.Services;

/// <summary>
/// Whether the price charts draw their averages (<see cref="HistoryAverage"/>), kept on the device through
/// <see cref="IPreferenceStore"/>: off by default in a station's details, where its prices come first, on by default in the
/// comparison, where an average says which station is cheaper better than prices that cross every day.
/// </summary>
public sealed class ChartAverages(IPreferenceStore preferences)
{
    public const string StationKey = "essence.history-average";
    public const string ComparisonKey = "essence.compare-average";

    private const string On = "on";
    private const string Off = "off";

    private Task? _loading;

    /// <summary>A station's price history draws the average of the map's fuel over its prices.</summary>
    public bool OnStation { get; private set; }

    /// <summary>The comparison draws each station's average in place of its prices.</summary>
    public bool OnComparison { get; private set; } = true;

    /// <summary>Reads the saved choices once; later calls return the same task.</summary>
    public Task LoadAsync() => _loading ??= LoadCoreAsync();

    public async Task ToggleStationAsync()
    {
        await LoadAsync();
        OnStation = !OnStation;
        await preferences.SetAsync(StationKey, OnStation ? On : Off);
    }

    public async Task ToggleComparisonAsync()
    {
        await LoadAsync();
        OnComparison = !OnComparison;
        await preferences.SetAsync(ComparisonKey, OnComparison ? On : Off);
    }

    /// <summary>Anything but what this class writes keeps the default.</summary>
    private async Task LoadCoreAsync()
    {
        OnStation = await preferences.GetAsync(StationKey) == On;
        OnComparison = await preferences.GetAsync(ComparisonKey) != Off;
    }
}
