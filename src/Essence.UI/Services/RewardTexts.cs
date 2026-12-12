using System.Globalization;
using Essence.Contracts;
using Essence.Hours;
using Essence.UI.Resources;
using Microsoft.Extensions.Localization;

namespace Essence.UI.Services;

/// <summary>What the app says of the rewards programs (<see cref="RewardPrograms"/>).</summary>
public static class RewardTexts
{
    /// <summary>Québec's date now: a program's last day (<see cref="RewardProgram.Until"/>) is Québec's.</summary>
    public static DateOnly Today(TimeProvider time) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(time.GetUtcNow(), QuebecTime.Eastern).DateTime);

    /// <summary>
    /// A program's name: its own ("Scene+", "CAA-Québec"), or for those named in words, the language's ("Irving Rewards",
    /// "Récompenses Irving").
    /// </summary>
    public static string Name(RewardProgram program, IStringLocalizer<Strings> l) =>
        l[$"Reward_{program.Id}"] is { ResourceNotFound: false } named ? named.Value : program.Name;

    /// <summary>A discount, short: "CAA-Québec −3¢".</summary>
    public static string Short(RewardProgram discount, IStringLocalizer<Strings> l) =>
        l["DiscountShort", Name(discount, l), discount.CentsPerLitre.ToString("0.#", CultureInfo.CurrentCulture)];

    /// <summary>The names of the discounts with these ids, in the catalog's order: "CAA-Québec, CIBC".</summary>
    public static string Names(IEnumerable<string> ids, IStringLocalizer<Strings> l)
    {
        var set = ids.ToHashSet(StringComparer.Ordinal);
        return string.Join(", ", RewardPrograms.Discounts.Where(d => set.Contains(d.Id)).Select(d => Name(d, l)));
    }

    /// <summary>
    /// What an answer's discount took off, in cents ("3"): the price posted less the price ranked, as the server counted it,
    /// whatever this app's catalog says. Null without a discount.
    /// </summary>
    public static string? OffCents(decimal? postedCents, decimal netCents) =>
        postedCents is { } posted && posted > netCents ? (posted - netCents).ToString("0.#", CultureInfo.CurrentCulture) : null;

    /// <summary>
    /// What an answer's discount took off: "3¢ off with CAA-Québec", or "3¢ off" when this app doesn't know the discount's
    /// name (a newer server's). Null without a discount.
    /// </summary>
    public static string? OffText(decimal? postedCents, decimal netCents, IReadOnlyList<string>? discounts, IStringLocalizer<Strings> l) =>
        OffCents(postedCents, netCents) is not { } off ? null
        : Names(discounts ?? [], l) is { Length: > 0 } names ? l["DiscountOffWith", off, names].Value
        : l["DiscountOff", off].Value;

    /// <summary>A price ranked less a discount, for a sentence: "159.9 with RBC"; the price alone without one.</summary>
    public static string PriceWith(decimal netCents, decimal? postedCents, IReadOnlyList<string>? discounts, IStringLocalizer<Strings> l)
    {
        var price = Formatting.Price(netCents, CultureInfo.CurrentCulture);
        return OffCents(postedCents, netCents) is not null && discounts is { Count: > 0 } ids && Names(ids, l) is { Length: > 0 } names
            ? l["PriceWithNames", price, names].Value
            : price;
    }

}
