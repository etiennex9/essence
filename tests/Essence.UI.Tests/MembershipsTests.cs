using Essence.Contracts;
using Essence.UI.Services;

namespace Essence.UI.Tests;

public class MembershipsTests
{
    private readonly MemoryPreferences _preferences = new();

    /// <summary>Two cars as an older version kept them, Costco on each car.</summary>
    private static string OldCars(bool first, bool second) =>
        $$"""
        [{"id":"a1","name":"Mazda3","fuel":"Super","fillLitres":45,"litresPer100Km":7.2,"costcoMember":{{(first ? "true" : "false")}},"spareKm":30,"maxDetourMinutes":10},
         {"id":"b2","name":"Corolla","fuel":"Régulier","fillLitres":40,"litresPer100Km":8.5,"costcoMember":{{(second ? "true" : "false")}},"spareKm":30,"maxDetourMinutes":10}]
        """;

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, true)]
    [InlineData(false, false, false)]
    public async Task A_member_on_any_car_is_a_member(bool first, bool second, bool member)
    {
        await _preferences.SetAsync(CarProfiles.StorageKey, OldCars(first, second));
        var memberships = new Memberships(_preferences);

        await memberships.LoadAsync();

        Assert.Equal(member, memberships.Costco);
        Assert.Empty(memberships.Discounts);
    }

    [Fact]
    public async Task Without_cars_no_one_is_a_member()
    {
        var memberships = new Memberships(_preferences);

        await memberships.LoadAsync();

        Assert.False(memberships.Costco);
        Assert.NotNull(await _preferences.GetAsync(Memberships.StorageKey));
    }

    [Fact]
    public async Task Cars_read_first_keep_the_member_when_they_are_written_again()
    {
        await _preferences.SetAsync(CarProfiles.StorageKey, OldCars(false, true));

        // The cars are read and written again, without Costco, before the memberships are ever read.
        var cars = new CarProfiles(_preferences);
        await cars.LoadAsync();
        await cars.SaveAsync(cars.Active with { FillLitres = 50 });
        Assert.DoesNotContain("costcoMember", await _preferences.GetAsync(CarProfiles.StorageKey));

        var memberships = new Memberships(_preferences);
        await memberships.LoadAsync();
        Assert.True(memberships.Costco);
    }

    [Fact]
    public async Task Saved_memberships_are_never_taken_from_the_cars_again()
    {
        await _preferences.SetAsync(CarProfiles.StorageKey, OldCars(true, false));
        await _preferences.SetAsync(Memberships.StorageKey, """{"costco":false,"discounts":["caa-quebec"]}""");
        var memberships = new Memberships(_preferences);

        await memberships.LoadAsync();

        Assert.False(memberships.Costco);
        Assert.Equal([RewardPrograms.CaaQuebec], memberships.Discounts);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"id":"a"}""")]
    [InlineData("[null,4,{\"costcoMember\":\"yes\"}]")]
    public async Task Unreadable_cars_make_no_member(string saved)
    {
        await _preferences.SetAsync(CarProfiles.StorageKey, saved);
        var memberships = new Memberships(_preferences);

        await memberships.LoadAsync();

        Assert.False(memberships.Costco);
    }

    [Fact]
    public async Task Choices_are_kept_once_each_in_the_catalogs_order()
    {
        var memberships = new Memberships(_preferences);
        var changes = 0;
        memberships.Changed += () => changes++;

        await memberships.SetDiscountAsync(RewardPrograms.CibcJournie, true);
        await memberships.SetDiscountAsync(RewardPrograms.CaaQuebec, true);
        await memberships.SetDiscountAsync(RewardPrograms.CaaQuebec, true);
        await memberships.SetDiscountAsync("air-miles", true);
        await memberships.SetCostcoAsync(true);

        var reloaded = new Memberships(_preferences);
        await reloaded.LoadAsync();
        Assert.True(reloaded.Costco);
        Assert.Equal([RewardPrograms.CaaQuebec, RewardPrograms.CibcJournie], reloaded.Discounts);
        Assert.True(reloaded.Has(RewardPrograms.CibcJournie));
        Assert.False(reloaded.Has(RewardPrograms.RbcPetroPoints));

        await reloaded.SetDiscountAsync(RewardPrograms.CaaQuebec, false);
        Assert.Equal([RewardPrograms.CibcJournie], reloaded.Discounts);

        // The load, three changes; the repeat and the unknown id change nothing.
        Assert.Equal(4, changes);
    }

    [Theory]
    [InlineData("""{"costco":true,"discounts":["cibc-journie","gone","cibc-journie",null]}""", true, "cibc-journie")]
    [InlineData("""{"discounts":null}""", false, "")]
    [InlineData("""{"costco":"yes"}""", false, "")]
    [InlineData("null", false, "")]
    public async Task Saved_choices_are_read_leniently(string saved, bool costco, string discounts)
    {
        await _preferences.SetAsync(Memberships.StorageKey, saved);
        var memberships = new Memberships(_preferences);

        await memberships.LoadAsync();

        Assert.Equal(costco, memberships.Costco);
        Assert.Equal(discounts, string.Join(',', memberships.Discounts));
    }
}
