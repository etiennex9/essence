using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Essence.UI.App.Widgets;
using Essence.UI.Services;

namespace Essence.UI.App.Alerts;

/// <summary>What an alert waits for.</summary>
public enum AlertKind
{
    /// <summary>The cheapest station near the place at or below a price per litre.</summary>
    Price,

    /// <summary>Prices around the place going up at a time they usually don't, by at least so many cents.</summary>
    Rise,
}

/// <summary>A price alert, checked in the background by the Android app (<see cref="AlertChecks"/>).</summary>
/// <param name="Place">Home, Work, another saved place, or where you last were (<see cref="WidgetPlaceRef.You"/>).</param>
/// <param name="Fuel">The fuel it watches: the map's when it was set up, kept when the map changes fuel.</param>
/// <param name="Cents">For a price, the price per litre it waits for, at or below; for a rise, the smallest rise it tells of.</param>
/// <param name="On">Off, it's kept but not checked.</param>
/// <param name="Generation">
/// Raised each time the alert is turned on, changed or put back (<see cref="PriceAlerts"/>): what its checks remembered of
/// it before doesn't count then, even when a check that was running writes it after.
/// </param>
public sealed record PriceAlert(string Id, AlertKind Kind, WidgetPlaceRef Place, string Fuel, decimal Cents, bool On = true, int Generation = 0)
{
    public const decimal MinPriceCents = 50;
    public const decimal MaxPriceCents = 300;

    /// <summary>
    /// A station counts as gone up at 5 ¢ (TrendRules.RiseTenths), so no rise the server tells of is smaller: a lower
    /// threshold would do what 5 does.
    /// </summary>
    public const decimal MinRiseCents = 5;

    public const decimal MaxRiseCents = 30;

    public const decimal DefaultRiseCents = MinRiseCents;

    /// <summary>
    /// What it's checked for: the kind, place, fuel and cents, and its <see cref="Generation"/>. Another starts it afresh,
    /// as a new alert (<see cref="AlertState"/>).
    /// </summary>
    [JsonIgnore]
    public string Condition => string.Create(CultureInfo.InvariantCulture, $"{Kind}|{AlertChecks.PlaceKey(Place)}|{Fuel}|{Cents}|{Generation}");

    /// <summary>Whether it watches the same as <paramref name="other"/>: the kind, place, fuel and cents.</summary>
    public bool Watches(PriceAlert other) => Kind == other.Kind && Place == other.Place && Fuel == other.Fuel && Cents == other.Cents;

    /// <summary>
    /// Cents as typed in the form, with a comma or a point; null when it isn't a number in range for <paramref name="kind"/>
    /// (Save waits then).
    /// </summary>
    public static decimal? ReadCents(string? text, AlertKind kind)
    {
        var (min, max) = kind == AlertKind.Rise ? (MinRiseCents, MaxRiseCents) : (MinPriceCents, MaxPriceCents);
        return decimal.TryParse((text ?? "").Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var cents)
               && cents >= min && cents <= max
            ? cents
            : null;
    }

    /// <summary>Cents as the form shows them to change: "159.9", "159,9" in French, "5".</summary>
    public static string CentsText(decimal cents, IFormatProvider culture) => cents.ToString("0.#", culture);

    /// <summary>The same alert with a known fuel, and its cents in range: a tenth of a cent for a price, whole cents for a rise.</summary>
    public PriceAlert Normalized() => this with
    {
        Place = Place ?? WidgetPlaceRef.You,
        Fuel = Fuels.Normalize(Fuel),
        Cents = Kind == AlertKind.Rise
            ? Math.Clamp(Math.Round(Cents, MidpointRounding.AwayFromZero), MinRiseCents, MaxRiseCents)
            : Math.Clamp(Math.Round(Cents, 1, MidpointRounding.AwayFromZero), MinPriceCents, MaxPriceCents),
    };
}

/// <summary>An alert deleted, and where it was in the list: Undo puts it back there.</summary>
public sealed record RemovedAlert(PriceAlert Alert, int Index);

/// <summary>
/// The price alerts set up on this device, at most <see cref="MaxAlerts"/>, kept through <see cref="IPreferenceStore"/> as
/// the cars and places are, and shared by every server: they name places, not stations. Only the Android app checks them
/// (<see cref="AlertChecks"/>) and shows them (<see cref="Opens"/>). Their quiet hours are kept beside them (<see cref="Quiet"/>).
/// </summary>
public sealed class PriceAlerts(IPreferenceStore preferences)
{
    public const string StorageKey = "essence.alerts";

    public const string QuietKey = "essence.alerts-quiet";

    /// <summary>More would be a lot of requests every 30 minutes, and a lot of notifications.</summary>
    public const int MaxAlerts = 5;

    /// <summary>MapPage's <c>?view=</c> for them.</summary>
    public const string View = "alerts";

    private readonly List<PriceAlert> _alerts = [];
    private Task? _loading;

    /// <summary>Raised after any change, including the saved alerts coming in.</summary>
    public event Action? Changed;

    /// <summary>In the order they were set up.</summary>
    public IReadOnlyList<PriceAlert> Alerts => _alerts;

    /// <summary>Room for another.</summary>
    public bool CanAdd => _alerts.Count < MaxAlerts;

    /// <summary>When no alert is told (<see cref="QuietHours"/>): 10 p.m. to 7 a.m. until changed.</summary>
    public QuietHours Quiet { get; private set; } = QuietHours.Default;

    /// <summary>
    /// Whether <c>?view=alerts</c> opens: only in a host that can post notifications (the Android app). On the web, or in a
    /// build that can't, it's ignored, as a view the page doesn't know.
    /// </summary>
    public static bool Opens(IAppHost? host) => host?.NotificationsAllowed is not null;

    /// <summary>Reads the saved alerts once; later calls return the same task.</summary>
    public Task LoadAsync() => _loading ??= LoadCoreAsync();

    /// <summary>Sets up another alert, unless there are <see cref="MaxAlerts"/> already; null then.</summary>
    public async Task<PriceAlert?> AddAsync(AlertKind kind, WidgetPlaceRef place, string fuel, decimal cents)
    {
        await LoadAsync();
        if (!CanAdd)
        {
            return null;
        }

        var alert = new PriceAlert(Guid.NewGuid().ToString("N")[..12], kind, place, fuel, cents).Normalized();
        _alerts.Add(alert);
        await WriteAsync();
        Changed?.Invoke();
        return alert;
    }

    /// <summary>
    /// Saves an alert's settings, or turns it on or off; one no longer set up is left out. Turned on or changed, it starts
    /// afresh (<see cref="PriceAlert.Generation"/>).
    /// </summary>
    public async Task SaveAsync(PriceAlert alert)
    {
        await LoadAsync();
        var index = _alerts.FindIndex(a => a.Id == alert.Id);
        if (index < 0)
        {
            return;
        }

        var old = _alerts[index];
        alert = (alert with { Generation = old.Generation }).Normalized();
        if (alert == old)
        {
            return;
        }

        if (alert.On && (!old.On || !alert.Watches(old)))
        {
            alert = alert with { Generation = old.Generation + 1 };
        }

        _alerts[index] = alert;
        await WriteAsync();
        Changed?.Invoke();
    }

    /// <summary>Deletes an alert; null when it wasn't set up.</summary>
    public async Task<RemovedAlert?> RemoveAsync(string id)
    {
        await LoadAsync();
        var index = _alerts.FindIndex(a => a.Id == id);
        if (index < 0)
        {
            return null;
        }

        var removed = new RemovedAlert(_alerts[index], index);
        _alerts.RemoveAt(index);
        await WriteAsync();
        Changed?.Invoke();
        return removed;
    }

    /// <summary>
    /// Undo: puts a deleted alert back where it was, if there's still room and it isn't back already. It starts afresh, as
    /// one turned back on.
    /// </summary>
    public async Task RestoreAsync(RemovedAlert removed)
    {
        await LoadAsync();
        if (!CanAdd || _alerts.Exists(a => a.Id == removed.Alert.Id))
        {
            return;
        }

        _alerts.Insert(Math.Clamp(removed.Index, 0, _alerts.Count), removed.Alert with { Generation = removed.Alert.Generation + 1 });
        await WriteAsync();
        Changed?.Invoke();
    }

    /// <summary>The saved alerts as they are now, for the background checks: read afresh each time, never kept.</summary>
    public static async Task<IReadOnlyList<PriceAlert>> ReadAsync(IPreferenceStore preferences)
    {
        if (await preferences.GetAsync(StorageKey) is not { Length: > 0 } json)
        {
            return [];
        }

        List<PriceAlert?>? saved;
        try
        {
            saved = JsonSerializer.Deserialize(json, AlertsJsonContext.Default.ListPriceAlert);
        }
        catch (JsonException)
        {
            return [];
        }

        // A broken or doubled entry is dropped, and anything past the limit (an older or newer version's).
        return (saved ?? [])
            .Where(a => a is { Id.Length: > 0, Place: not null, Fuel: not null } && Enum.IsDefined(a.Kind))
            .Select(a => a!.Normalized())
            .DistinctBy(a => a.Id)
            .Take(MaxAlerts)
            .ToList();
    }

    /// <summary>Changes the quiet hours, for every alert.</summary>
    public async Task SaveQuietAsync(QuietHours quiet)
    {
        await LoadAsync();
        quiet = quiet.Normalized();
        if (quiet == Quiet)
        {
            return;
        }

        Quiet = quiet;
        await preferences.SetAsync(QuietKey, JsonSerializer.Serialize(quiet, AlertsJsonContext.Default.QuietHours));
        Changed?.Invoke();
    }

    /// <summary>The quiet hours as saved, for the background checks; the default ones when none are, or they can't be read.</summary>
    public static async Task<QuietHours> ReadQuietAsync(IPreferenceStore preferences)
    {
        if (await preferences.GetAsync(QuietKey) is not { Length: > 0 } json)
        {
            return QuietHours.Default;
        }

        try
        {
            return JsonSerializer.Deserialize(json, AlertsJsonContext.Default.QuietHours)?.Normalized() ?? QuietHours.Default;
        }
        catch (JsonException)
        {
            return QuietHours.Default;
        }
    }

    private async Task LoadCoreAsync()
    {
        var saved = await ReadAsync(preferences);
        var quiet = await ReadQuietAsync(preferences);
        _alerts.AddRange(saved);
        Quiet = quiet;
        if (saved.Count > 0 || quiet != QuietHours.Default)
        {
            Changed?.Invoke();
        }
    }

    private ValueTask WriteAsync() =>
        preferences.SetAsync(StorageKey, JsonSerializer.Serialize(_alerts.ToList<PriceAlert?>(), AlertsJsonContext.Default.ListPriceAlert));
}

/// <summary>Source-generated (trim-safe) serialization of the alerts and what their checks remember.</summary>
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, UseStringEnumConverter = true)]
[JsonSerializable(typeof(List<PriceAlert?>))]
[JsonSerializable(typeof(AlertState))]
[JsonSerializable(typeof(QuietHours))]
internal sealed partial class AlertsJsonContext : JsonSerializerContext;
