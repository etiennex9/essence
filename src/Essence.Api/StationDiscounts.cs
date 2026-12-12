using Essence.Contracts;

namespace Essence.Api;

/// <summary>
/// The discounts at the pump a driver has (<see cref="RewardPrograms.Discounts"/>), on Québec's date: Best near you and
/// Best on the way rank each station by its price less what it takes off.
/// </summary>
public sealed class StationDiscounts(IReadOnlyCollection<RewardProgram> programs, DateOnly today)
{
    /// <summary>
    /// The ids of the discounts counted, those still offered today, for the answer's <c>discounts</c>: null for none, as from
    /// an older API, so the app never says it counted one it didn't.
    /// </summary>
    public IReadOnlyList<string>? Counted { get; } =
        programs.Where(p => p.IsCurrent(today)).Select(p => p.Id).ToList() is { Count: > 0 } ids ? ids : null;

    /// <summary>No discount: every station at its posted price.</summary>
    public static StationDiscounts None { get; } = new([], DateOnly.MinValue);

    internal const string Description =
        "Discounts at the pump the driver has, comma-separated: `caa-quebec` (3¢/L at Shell), `rbc-petro-points` (3¢/L at "
        + "Petro-Canada), `cibc-journie` (3¢/L at Ultramar, but not where the store is a Couche-Tard). A station that takes "
        + "one is ranked at its price less the discount: its `priceCents` is that, `postedPriceCents` the price posted, and "
        + "`discounts` the ids counted there. The answer's own `discounts` lists those counted at all (still offered). An id "
        + "the server doesn't know is skipped; more than 16 are refused.";

    /// <summary>The driver's discounts <paramref name="ids"/> names, today; null when it names too many.</summary>
    public static StationDiscounts? Parse(string? ids, DateTimeOffset now) =>
        RewardPrograms.Parse(ids) is { } programs ? new StationDiscounts(programs, PositionReview.Today(now)) : null;

    /// <summary>The discounts the station takes.</summary>
    public IReadOnlyList<RewardProgram> At(SnapshotStation station) => RewardPrograms.At(programs, station.Brand, station.Name, today);

    /// <summary>What the station takes off each litre, in cents; 0 for none.</summary>
    public decimal CentsAt(SnapshotStation station) => At(station).Sum(p => p.CentsPerLitre);

    /// <summary>
    /// For an answer whose price is <paramref name="netCents"/>: the price posted and the ids counted, or nulls when the
    /// station takes none of the driver's discounts (as from an older API).
    /// </summary>
    public (decimal? PostedCents, IReadOnlyList<string>? Ids) Describe(SnapshotStation station, decimal netCents)
    {
        var applied = At(station);
        return applied.Count == 0 ? (null, null) : (netCents + applied.Sum(p => p.CentsPerLitre), [.. applied.Select(p => p.Id)]);
    }
}
