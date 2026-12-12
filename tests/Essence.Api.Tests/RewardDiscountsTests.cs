using Essence.Api.Endpoints;
using Essence.Contracts;
using Essence.Ranking;

namespace Essence.Api.Tests;

/// <summary>
/// The driver's discounts at the pump (<c>discounts</c> on /stations/best and /trips/best): which stations take each,
/// and Best near you ranking them at their price less it. The endpoints read the database, which these tests don't
/// have: the rules are checked on the stations given here.
/// </summary>
public sealed class RewardDiscountsTests
{
    private const short Regular = 1;

    private static readonly DateTimeOffset December = new(2026, 12, 11, 17, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("caa-quebec", "caa-quebec")]
    [InlineData(" cibc-journie , caa-quebec,caa-quebec", "caa-quebec,cibc-journie")]
    [InlineData("air-miles,rbc-petro-points", "rbc-petro-points")]
    [InlineData("CAA-QUEBEC", "")]
    public void Discounts_are_ids_separated_by_commas_and_unknown_ones_are_skipped(string? text, string ids) =>
        Assert.Equal(ids, string.Join(',', RewardPrograms.Parse(text)!.Select(p => p.Id)));

    [Fact]
    public void At_most_16_ids_are_taken()
    {
        Assert.NotNull(RewardPrograms.Parse(string.Join(',', Enumerable.Repeat("caa-quebec", 16))));
        Assert.Null(RewardPrograms.Parse(string.Join(',', Enumerable.Repeat("caa-quebec", 17))));
        Assert.Null(StationDiscounts.Parse(string.Join(',', Enumerable.Repeat("x", 17)), December));
    }

    [Theory]
    [InlineData("caa-quebec", "Shell", "Dépanneur du Coin", 3)]
    [InlineData("caa-quebec", "Shell", "Couche-Tard #1306", 3)]
    [InlineData("caa-quebec", "Esso", "Dépanneur du Coin", 0)]
    [InlineData("rbc-petro-points", "Petro-Canada", "Dépanneur SPRINT Relais", 3)]
    [InlineData("rbc-petro-points", "Canadian Tire", "Essence+", 0)]
    [InlineData("cibc-journie", "Ultramar", "DÉPANNEUR CHEZ GIBB INC", 3)]
    [InlineData("cibc-journie", "Ultramar", "Couche-Tard #140", 0)]
    [InlineData("cibc-journie", "Ultramar", "COUCHE-TARD INC", 0)]
    [InlineData("cibc-journie", "Crevier", "AU COIN DE L'OURS", 0)]
    [InlineData("cibc-journie", null, "Garage", 0)]
    [InlineData("caa-quebec,rbc-petro-points,cibc-journie", "Petro-Canada", "Relais", 3)]
    public void Each_discount_is_taken_at_its_brands_stations(string ids, string? brand, string name, decimal cents)
    {
        var discounts = StationDiscounts.Parse(ids, December)!;

        Assert.Equal(cents, discounts.CentsAt(Station(1, brand, name, 160m)));
    }

    [Fact]
    public void A_discount_past_its_last_day_in_Quebec_is_no_longer_counted()
    {
        var shell = Station(1, "Shell", "Shell", 160m);

        // CAA-Québec's runs until February 28, 2027: 11:59 p.m. in Montréal is already March 1 in UTC.
        Assert.Equal(3, StationDiscounts.Parse("caa-quebec", new DateTimeOffset(2027, 3, 1, 4, 59, 0, TimeSpan.Zero))!.CentsAt(shell));
        Assert.Equal(0, StationDiscounts.Parse("caa-quebec", new DateTimeOffset(2027, 3, 1, 5, 0, 0, TimeSpan.Zero))!.CentsAt(shell));
    }

    [Fact]
    public void An_answer_says_the_price_posted_and_the_discounts_counted_only_where_one_is()
    {
        var discounts = StationDiscounts.Parse("caa-quebec,cibc-journie", December)!;

        var (posted, ids) = discounts.Describe(Station(1, "Shell", "Shell", 160.9m), 157.9m);
        Assert.Equal(160.9m, posted);
        Assert.Equal(["caa-quebec"], ids!);
        Assert.Equal((null, null), discounts.Describe(Station(2, "Esso", "Esso", 158.9m), 158.9m));
        Assert.Equal((null, null), StationDiscounts.None.Describe(Station(1, "Shell", "Shell", 160.9m), 160.9m));
    }

    [Fact]
    public void An_answer_says_which_discounts_it_counted_those_still_offered_or_none()
    {
        Assert.Equal(["caa-quebec", "cibc-journie"], StationDiscounts.Parse("cibc-journie,caa-quebec,air-miles", December)!.Counted!);
        Assert.Equal(["cibc-journie"], StationDiscounts.Parse("caa-quebec,cibc-journie", new DateTimeOffset(2027, 3, 2, 0, 0, 0, TimeSpan.Zero))!.Counted!);
        Assert.Null(StationDiscounts.Parse("caa-quebec", new DateTimeOffset(2027, 3, 2, 0, 0, 0, TimeSpan.Zero))!.Counted);
        Assert.Null(StationDiscounts.Parse(null, December)!.Counted);
        Assert.Null(StationDiscounts.None.Counted);
    }

    [Fact]
    public void Eligible_stations_are_at_their_price_less_the_drivers_discounts()
    {
        IReadOnlyList<SnapshotStation> stations = [Station(1, "Shell", "Shell", 160.9m), Station(2, "Esso", "Esso", 158.9m)];

        var posted = StationEndpoints.Eligible(stations, Regular, costco: false, 45.5, -73.56);
        var net = StationEndpoints.Eligible(stations, Regular, costco: false, 45.5, -73.56, StationDiscounts.Parse("caa-quebec", December));

        Assert.Equal([160.9m, 158.9m], posted.Select(s => s.PriceCents));
        Assert.Equal([157.9m, 158.9m], net.Select(s => s.PriceCents));
    }

    [Fact]
    public void A_discount_changes_the_pick_and_the_closest_is_counted_at_its_own_net_price()
    {
        // The Esso is the closest; a Shell 2¢ dearer, a little farther. Without CAA, nothing saves enough to drive on.
        IReadOnlyList<SnapshotStation> stations = [Station(1, "Esso", "Esso", 158.9m, 45.5000), Station(2, "Shell", "Shell", 160.9m, 45.5010)];
        var car = new Car(40, 8.5m);

        var without = Ranked(stations, null);
        Assert.Equal(1, without.Pick.Id);

        var withCaa = Ranked(stations, StationDiscounts.Parse("caa-quebec", December));
        Assert.Equal(2, withCaa.Pick.Id);
        Assert.Equal(157.9m, withCaa.Pick.Candidate.PriceCents);
        Assert.Equal(withCaa.Reference.Cost - withCaa.Pick.Cost, withCaa.Pick.Saves);

        // The closest a Shell too: the savings are counted against its price less CAA, not its posted one.
        IReadOnlyList<SnapshotStation> shells = [Station(1, "Shell", "Shell", 160.9m, 45.5000), Station(2, "Esso", "Esso", 158.9m, 45.5010)];
        var reference = Ranked(shells, StationDiscounts.Parse("caa-quebec", December)).Reference;
        Assert.Equal(1, reference.Id);
        Assert.Equal(Costs.Fill(157.9m, car, reference.Candidate.ExtraKm), reference.Cost);

        NearbyRanking Ranked(IReadOnlyList<SnapshotStation> all, StationDiscounts? discounts) =>
            NearYou.Rank(
                [.. StationEndpoints.Eligible(all, Regular, costco: false, 45.4990, -73.56, discounts)
                    .Select(s => NearYou.Estimate(s.Station.Id, s.PriceCents, s.Km))],
                car, maxDetourMinutes: 10, byRoad: true)!;
    }

    private static SnapshotStation Station(long id, string? brand, string name, decimal regular, double latitude = 45.5) =>
        new(id, name, brand, "En opération", $"{id} rue Principale", latitude, -73.56, MembersOnly: false,
            [new SnapshotPrice(Regular, regular, IsAvailable: true)]);
}
