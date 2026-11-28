using System.Text.Json;
using Essence.UI.Services;

namespace Essence.UI.App.Alerts;

/// <summary>
/// What the alerts' checks remember from one run to the next (<see cref="AlertChecks"/>): which price alerts told already,
/// and when a rise was last told of near each place. Kept per server (<see cref="ServerScopedPreferences"/>): another
/// server's prices start afresh.
/// </summary>
public sealed class AlertState
{
    public const string StorageKey = "essence.alert-state";

    /// <summary>Each price alert's, by its id.</summary>
    public Dictionary<string, PriceAlertMemo> Prices { get; init; } = [];

    /// <summary>When a rise was last told of, by place and fuel (<see cref="AlertChecks.RiseKey"/>).</summary>
    public Dictionary<string, DateTimeOffset> Rises { get; init; } = [];

    public static async ValueTask<AlertState> ReadAsync(IPreferenceStore preferences)
    {
        if (await preferences.GetAsync(StorageKey) is not { Length: > 0 } json)
        {
            return new AlertState();
        }

        try
        {
            return JsonSerializer.Deserialize(json, AlertsJsonContext.Default.AlertState) ?? new AlertState();
        }
        catch (JsonException)
        {
            return new AlertState();
        }
    }

    public static ValueTask WriteAsync(IPreferenceStore preferences, AlertState state) =>
        preferences.SetAsync(StorageKey, JsonSerializer.Serialize(state, AlertsJsonContext.Default.AlertState));
}

/// <summary>Where a price alert is.</summary>
/// <param name="Condition">What it was checked for (<see cref="PriceAlert.Condition"/>): an alert changed since starts afresh.</param>
/// <param name="Told">
/// It told, and the price hasn't gone back above it since: it doesn't tell again until it has.
/// </param>
/// <param name="ToldAt">When it last told: it doesn't tell again within <see cref="AlertChecks.PriceAgainAfter"/>.</param>
public sealed record PriceAlertMemo(string Condition, bool Told, DateTimeOffset? ToldAt);
