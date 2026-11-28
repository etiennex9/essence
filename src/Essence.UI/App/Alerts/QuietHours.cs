using System.Text.Json.Serialization;

namespace Essence.UI.App.Alerts;

/// <summary>
/// When the alerts keep quiet, on the device's clock: nothing is told from <paramref name="From"/> to <paramref name="To"/>,
/// and what's still so then is told at the first check after <paramref name="To"/> (<see cref="AlertChecks"/>). Set in the
/// alerts' panel, for all of them; 10 p.m. to 7 a.m. until changed.
/// </summary>
/// <param name="On">Off, alerts come at any hour.</param>
/// <param name="From">When they start; after <paramref name="To"/>, they go past midnight.</param>
/// <param name="To">When they end. The same as <paramref name="From"/>, there are none.</param>
public sealed record QuietHours(bool On, TimeOnly From, TimeOnly To)
{
    public static QuietHours Default { get; } = new(true, new TimeOnly(22, 0), new TimeOnly(7, 0));

    /// <summary>Whether any time is quiet: on, and not from a time to the same time.</summary>
    [JsonIgnore]
    public bool Any => On && From != To;

    /// <summary>Whether <paramref name="at"/> is quiet: from <see cref="From"/> to just before <see cref="To"/>.</summary>
    public bool Covers(TimeOnly at) => Any && (From < To ? at >= From && at < To : at >= From || at < To);

    /// <summary>Whether <paramref name="now"/> is quiet on the clock of <paramref name="zone"/>, the device's.</summary>
    public bool Covers(DateTimeOffset now, TimeZoneInfo zone) => Covers(TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime));

    /// <summary>The same hours to the minute: a time typed with seconds keeps none.</summary>
    public QuietHours Normalized() => this with { From = new TimeOnly(From.Hour, From.Minute), To = new TimeOnly(To.Hour, To.Minute) };
}
