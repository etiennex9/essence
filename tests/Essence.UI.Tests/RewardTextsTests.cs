using System.Globalization;
using Essence.Contracts;
using Essence.UI.Resources;
using Essence.UI.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Essence.UI.Tests;

public sealed class RewardTextsTests : IDisposable
{
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
    private readonly CultureInfo _uiCulture = CultureInfo.CurrentUICulture;
    private readonly IStringLocalizer<Strings> _l = new StringLocalizer<Strings>(
        new ResourceManagerStringLocalizerFactory(Options.Create(new LocalizationOptions()), NullLoggerFactory.Instance));

    public RewardTextsTests() => (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (new CultureInfo("en-CA"), new CultureInfo("en-CA"));

    public void Dispose() => (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (_culture, _uiCulture);

    [Fact]
    public void What_was_taken_off_comes_from_the_answer_not_the_catalog()
    {
        // A server that counts CAA-Québec as 4¢ (renewed): the app says what it took off.
        Assert.Equal("4", RewardTexts.OffCents(155.9m, 151.9m));
        Assert.Equal("4¢ off with CAA-Québec", RewardTexts.OffText(155.9m, 151.9m, [RewardPrograms.CaaQuebec], _l));
        Assert.Null(RewardTexts.OffCents(null, 151.9m));
        Assert.Null(RewardTexts.OffText(151.9m, 151.9m, [RewardPrograms.CaaQuebec], _l));
    }

    [Fact]
    public void A_discount_this_app_doesnt_know_is_said_without_a_name()
    {
        Assert.Equal("3¢ off", RewardTexts.OffText(154.9m, 151.9m, ["scotia-shell"], _l));
        Assert.Equal("151.9", RewardTexts.PriceWith(151.9m, 154.9m, ["scotia-shell"], _l));
    }

    [Fact]
    public void A_price_less_a_discount_says_which_in_a_sentence()
    {
        Assert.Equal("159.9 with RBC", RewardTexts.PriceWith(159.9m, 162.9m, [RewardPrograms.RbcPetroPoints], _l));
        Assert.Equal("162.9", RewardTexts.PriceWith(162.9m, null, null, _l));
        Assert.Equal("CAA-Québec, CIBC", RewardTexts.Names([RewardPrograms.CibcJournie, RewardPrograms.CaaQuebec], _l));
    }

    [Fact]
    public void In_French()
    {
        (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (new CultureInfo("fr-CA"), new CultureInfo("fr-CA"));

        Assert.Equal("3 ¢ de rabais avec CAA-Québec", RewardTexts.OffText(154.9m, 151.9m, [RewardPrograms.CaaQuebec], _l));
        Assert.Equal("159,9 avec RBC", RewardTexts.PriceWith(159.9m, 162.9m, [RewardPrograms.RbcPetroPoints], _l));
        Assert.Equal("Mes Récompenses Sonic", RewardTexts.Name(RewardPrograms.Points.Single(p => p.Id == "sonic"), _l));
    }

    [Fact]
    public void Today_is_Quebecs_date()
    {
        // 11:30 p.m. in Montréal on February 28 is March 1 in UTC.
        var time = new FakeTimeProvider(new DateTimeOffset(2027, 3, 1, 4, 30, 0, TimeSpan.Zero));

        Assert.Equal(new DateOnly(2027, 2, 28), RewardTexts.Today(time));
    }

    [Theory]
    [InlineData("Shell", "Shell 1", "caa-quebec,scene-plus")]
    [InlineData("Petro-Canada", "Relais", "rbc-petro-points,petro-points,triangle")]
    [InlineData("Canadian Tire", "Essence+", "petro-points,triangle")]
    [InlineData("Ultramar", "Dépanneur", "cibc-journie,journie")]
    [InlineData("Ultramar", "COUCHE-TARD INC", "")]
    [InlineData("Crevier", "Crevier", "")]
    [InlineData("Esso", "Couche-Tard #1306", "pc-optimum")]
    [InlineData("Irving", "Couche-Tard #40", "irving-rewards")]
    [InlineData("Sonic", "Sonic", "sonic")]
    [InlineData("Harnois", "Harnois", "")]
    [InlineData(null, "Garage", "")]
    public void A_stations_programs_are_its_brands(string? brand, string name, string ids) =>
        Assert.Equal(ids, string.Join(',', RewardPrograms.TakenAt(brand, name, new DateOnly(2026, 12, 12)).Select(p => p.Id)));

    [Fact]
    public void A_program_past_its_last_day_is_no_longer_named()
    {
        Assert.Equal("scene-plus", string.Join(',', RewardPrograms.TakenAt("Shell", "Shell", new DateOnly(2027, 3, 1)).Select(p => p.Id)));
    }

    [Fact]
    public async Task Only_the_discounts_still_offered_are_in_effect()
    {
        var memberships = new Memberships(new MemoryPreferences());
        await memberships.SetDiscountAsync(RewardPrograms.CaaQuebec, true);
        await memberships.SetDiscountAsync(RewardPrograms.RbcPetroPoints, true);

        Assert.Equal(
            [RewardPrograms.CaaQuebec, RewardPrograms.RbcPetroPoints],
            memberships.InEffect(new FakeTimeProvider(new DateTimeOffset(2027, 3, 1, 4, 59, 0, TimeSpan.Zero))));
        Assert.Equal(
            [RewardPrograms.RbcPetroPoints],
            memberships.InEffect(new FakeTimeProvider(new DateTimeOffset(2027, 3, 1, 5, 0, 0, TimeSpan.Zero))));
    }
}
