namespace Essence.Contracts;

/// <summary>What a program gives at the pump.</summary>
public enum RewardKind
{
    /// <summary>Cents off each litre, on the receipt: it changes what the fill-up costs, so Best counts it.</summary>
    Discount,

    /// <summary>Points worth a little later: shown on a station's card, never counted.</summary>
    Points,
}

/// <summary>A rewards program a station may take, by its brand.</summary>
/// <param name="Id">How the app and the API name it: <c>caa-quebec</c>.</param>
/// <param name="Name">Its own name, the same in French and English: "CAA-Québec", "Scene+".</param>
/// <param name="CentsPerLitre">What a <see cref="RewardKind.Discount"/> takes off each litre; 0 for points.</param>
/// <param name="BrandSlugs">The brands whose stations take it, by <see cref="Brands.Slugify"/>.</param>
/// <param name="Until">The last day it's offered, when its terms say so; null when they don't.</param>
/// <param name="NotAtCoucheTardStores">
/// Not taken where the station's store is a Couche-Tard (the feed names those "COUCHE-TARD INC", "Couche-Tard #140"…):
/// Journie at Ultramar's.
/// </param>
public sealed record RewardProgram(
    string Id,
    string Name,
    RewardKind Kind,
    decimal CentsPerLitre,
    IReadOnlyList<string> BrandSlugs,
    DateOnly? Until = null,
    bool NotAtCoucheTardStores = false)
{
    /// <summary>Still offered on <paramref name="today"/> (Québec's date).</summary>
    public bool IsCurrent(DateOnly today) => Until is not { } until || today <= until;

    /// <summary>A station of this brand, with this name, takes it.</summary>
    public bool IsTakenAt(string? brand, string? stationName) =>
        !string.IsNullOrWhiteSpace(brand)
        && BrandSlugs.Contains(Brands.Slugify(brand))
        && !(NotAtCoucheTardStores && RewardPrograms.IsCoucheTardStore(stationName));
}

/// <summary>
/// The rewards programs of Québec's stations (December 2026; docs/rewards-programs.md says where each comes from and when
/// to look again). Only the discounts at the pump are counted, and only those the driver has (Settings → Features); the
/// points programs are named on a station's card. Shared by the API and the UI.
/// </summary>
public static class RewardPrograms
{
    public const string CaaQuebec = "caa-quebec";
    public const string RbcPetroPoints = "rbc-petro-points";
    public const string CibcJournie = "cibc-journie";

    /// <summary>The most discounts a request may name: more is surely not a driver's.</summary>
    public const int MaxDiscounts = 16;

    /// <summary>The discounts a driver may say they have, in the order Settings lists them.</summary>
    public static IReadOnlyList<RewardProgram> Discounts { get; } =
    [
        // A CAA-Québec member's card, shown at the pump: 3¢/L at Shell, with Scene+ points too. Until February 28, 2027.
        new(CaaQuebec, "CAA-Québec", RewardKind.Discount, 3, ["shell"], new DateOnly(2027, 2, 28)),

        // An RBC card linked to Petro-Points, paid with: 3¢/L at Petro-Canada.
        new(RbcPetroPoints, "RBC", RewardKind.Discount, 3, ["petro-canada"]),

        // A CIBC card linked to Journie, paid with: 3¢/L at Ultramar, where Journie is taken. journie.ca's locator
        // (December 2026) says Ultramar's stations with a Couche-Tard store don't take it, nor Crevier's (76 of 77).
        new(CibcJournie, "CIBC", RewardKind.Discount, 3, ["ultramar"], NotAtCoucheTardStores: true),
    ];

    /// <summary>The points programs, named on a station's card.</summary>
    public static IReadOnlyList<RewardProgram> Points { get; } =
    [
        new("petro-points", "Petro-Points", RewardKind.Points, 0, ["petro-canada", "canadian-tire"]),
        new("triangle", "Triangle", RewardKind.Points, 0, ["canadian-tire", "petro-canada"]),
        new("pc-optimum", "PC Optimum", RewardKind.Points, 0, ["esso", "mobil"]),
        new("scene-plus", "Scene+", RewardKind.Points, 0, ["shell"]),
        new("journie", "Journie", RewardKind.Points, 0, ["ultramar"], NotAtCoucheTardStores: true),
        new("irving-rewards", "Irving", RewardKind.Points, 0, ["irving"]),
        new("sonic", "Sonic", RewardKind.Points, 0, ["sonic"]),
    ];

    /// <summary>The discount with this id; null for any other.</summary>
    public static RewardProgram? Discount(string id) => Discounts.FirstOrDefault(d => d.Id == id);

    /// <summary>
    /// The discounts named in <paramref name="ids"/> ("caa-quebec,cibc-journie"), each once, in <see cref="Discounts"/>'s
    /// order. An id this catalog doesn't know is skipped: an app newer than the server may name one it hasn't heard of yet.
    /// Null when there are more than <see cref="MaxDiscounts"/>.
    /// </summary>
    public static IReadOnlyList<RewardProgram>? Parse(string? ids)
    {
        var named = (ids ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return named.Length > MaxDiscounts ? null : [.. Discounts.Where(d => named.Contains(d.Id, StringComparer.Ordinal))];
    }

    /// <summary>The discounts among <paramref name="discounts"/> that a station takes on <paramref name="today"/>.</summary>
    public static IReadOnlyList<RewardProgram> At(
        IReadOnlyCollection<RewardProgram> discounts, string? brand, string? stationName, DateOnly today) =>
        discounts.Count == 0 ? [] : [.. discounts.Where(d => d.IsCurrent(today) && d.IsTakenAt(brand, stationName))];

    /// <summary>Every program a station takes on <paramref name="today"/>: its discounts, then its points.</summary>
    public static IReadOnlyList<RewardProgram> TakenAt(string? brand, string? stationName, DateOnly today) =>
        [.. Discounts.Concat(Points).Where(p => p.IsCurrent(today) && p.IsTakenAt(brand, stationName))];

    /// <summary>
    /// The station is a Couche-Tard store, whatever brand of gas it sells: the feed names those "COUCHE-TARD INC" (the 7
    /// Ultramar ones in December 2026), "Couche-Tard inc." or "Couche-Tard #140" (by the number Circle K's locator has).
    /// </summary>
    public static bool IsCoucheTardStore(string? stationName) =>
        !string.IsNullOrWhiteSpace(stationName) && Brands.Slugify(stationName).Contains("couche-tard", StringComparison.Ordinal);
}
