using System.Globalization;
using Essence.UI.App;
using Essence.UI.App.Alerts;
using Essence.UI.App.Widgets;
using Essence.UI.Services;

namespace Essence.UI.Tests;

/// <summary>The price alerts kept on the device (<see cref="PriceAlerts"/>), and where their view opens.</summary>
public class PriceAlertsTests
{
    private readonly MemoryPreferences _preferences = new();

    [Fact]
    public async Task Alerts_are_kept_in_the_order_they_were_set_up()
    {
        var alerts = new PriceAlerts(_preferences);
        var home = await alerts.AddAsync(AlertKind.Price, new WidgetPlaceRef(PlaceKind.Home), "Super", 159.9m);
        var you = await alerts.AddAsync(AlertKind.Rise, WidgetPlaceRef.You, "Diesel", 5m);

        var read = await PriceAlerts.ReadAsync(_preferences);

        Assert.Equal([home!, you!], read);
        Assert.Equal(PlaceKind.Home, read[0].Place.Kind);
        Assert.True(read[1].Place.IsYou);
        var again = new PriceAlerts(_preferences);
        await again.LoadAsync();
        Assert.Equal([home!, you!], again.Alerts);
    }

    [Fact]
    public async Task There_are_five_at_most()
    {
        var alerts = new PriceAlerts(_preferences);
        for (var i = 0; i < PriceAlerts.MaxAlerts; i++)
        {
            Assert.NotNull(await alerts.AddAsync(AlertKind.Price, WidgetPlaceRef.You, Fuels.Default, 150m + i));
        }

        Assert.False(alerts.CanAdd);
        Assert.Null(await alerts.AddAsync(AlertKind.Price, WidgetPlaceRef.You, Fuels.Default, 140m));
        Assert.Equal(PriceAlerts.MaxAlerts, (await PriceAlerts.ReadAsync(_preferences)).Count);
    }

    // Decimals as text: a double cast to decimal keeps its binary value since .NET 11 (159.9 is 159.900000000000005684…).
    [Theory]
    [InlineData(AlertKind.Price, "159.94", "159.9")]
    [InlineData(AlertKind.Price, "12", "50")]
    [InlineData(AlertKind.Price, "999", "300")]
    [InlineData(AlertKind.Rise, "4.5", "5")]
    [InlineData(AlertKind.Rise, "0", "5")]
    [InlineData(AlertKind.Rise, "5.5", "6")]
    [InlineData(AlertKind.Rise, "99", "30")]
    public async Task Cents_are_kept_in_range_a_tenth_for_a_price_whole_for_a_rise(AlertKind kind, string typed, string kept)
    {
        var alert = await new PriceAlerts(_preferences).AddAsync(
            kind, WidgetPlaceRef.You, "kerosene", decimal.Parse(typed, CultureInfo.InvariantCulture));

        Assert.Equal(decimal.Parse(kept, CultureInfo.InvariantCulture), alert!.Cents);
        Assert.Equal(Fuels.Default, alert.Fuel);
    }

    [Fact]
    public async Task A_deleted_alert_comes_back_where_it_was_with_undo()
    {
        var alerts = new PriceAlerts(_preferences);
        var first = await alerts.AddAsync(AlertKind.Price, WidgetPlaceRef.You, Fuels.Default, 150m);
        var second = await alerts.AddAsync(AlertKind.Price, WidgetPlaceRef.You, Fuels.Default, 151m);
        var third = await alerts.AddAsync(AlertKind.Price, WidgetPlaceRef.You, Fuels.Default, 152m);

        var removed = await alerts.RemoveAsync(second!.Id);
        Assert.Equal([first!, third!], alerts.Alerts);

        await alerts.RestoreAsync(removed!);
        await alerts.RestoreAsync(removed!);
        var read = await PriceAlerts.ReadAsync(_preferences);
        Assert.Equal([first!.Id, second.Id, third!.Id], read.Select(a => a.Id));
        // Put back, it starts afresh.
        Assert.Equal(second with { Generation = second.Generation + 1 }, read[1]);
    }

    [Fact]
    public async Task An_alert_turned_back_on_or_changed_starts_afresh()
    {
        var alerts = new PriceAlerts(_preferences);
        var alert = (await alerts.AddAsync(AlertKind.Price, new WidgetPlaceRef(PlaceKind.Home), Fuels.Default, 150m))!;
        var conditions = new List<string> { alert.Condition };

        await alerts.SaveAsync(alert with { On = false });
        Assert.Equal(alert.Condition, alerts.Alerts[0].Condition);

        await alerts.SaveAsync(alerts.Alerts[0] with { On = true });
        conditions.Add(alerts.Alerts[0].Condition);
        await alerts.SaveAsync(alerts.Alerts[0] with { Cents = 151m });
        conditions.Add(alerts.Alerts[0].Condition);
        await alerts.SaveAsync(alerts.Alerts[0] with { Fuel = "Diesel" });
        conditions.Add(alerts.Alerts[0].Condition);
        await alerts.SaveAsync(alerts.Alerts[0] with { Place = new WidgetPlaceRef(PlaceKind.Work) });
        conditions.Add(alerts.Alerts[0].Condition);
        Assert.Equal(conditions.Count, conditions.Distinct().Count());

        // Saved as it is (the form's Save with nothing changed), and with an older generation: nothing changes.
        var saved = alerts.Alerts[0];
        await alerts.SaveAsync(saved with { On = true });
        await alerts.SaveAsync(saved with { Generation = 0 });
        Assert.Equal(saved, Assert.Single(await PriceAlerts.ReadAsync(_preferences)));
    }

    [Theory]
    [InlineData("159.9", AlertKind.Price, "159.9")]
    [InlineData("159,9", AlertKind.Price, "159.9")]
    [InlineData(" 160 ", AlertKind.Price, "160")]
    [InlineData("158,", AlertKind.Price, "158")]
    [InlineData("300", AlertKind.Price, "300")]
    [InlineData("300.1", AlertKind.Price, null)]
    [InlineData("49.9", AlertKind.Price, null)]
    [InlineData("-150", AlertKind.Price, null)]
    [InlineData("", AlertKind.Price, null)]
    [InlineData("abc", AlertKind.Price, null)]
    [InlineData("5", AlertKind.Rise, "5")]
    [InlineData("30", AlertKind.Rise, "30")]
    [InlineData("4", AlertKind.Rise, null)]
    [InlineData("31", AlertKind.Rise, null)]
    public void The_form_reads_cents_with_a_comma_or_a_point_in_range(string typed, AlertKind kind, string? read) =>
        Assert.Equal(read is null ? null : decimal.Parse(read, CultureInfo.InvariantCulture), PriceAlert.ReadCents(typed, kind));

    [Theory]
    [InlineData("en-CA", "159.9")]
    [InlineData("fr-CA", "159,9")]
    public void The_form_shows_cents_as_typed_in_the_language(string culture, string shown)
    {
        var text = PriceAlert.CentsText(159.9m, CultureInfo.GetCultureInfo(culture));

        Assert.Equal(shown, text);
        Assert.Equal(159.9m, PriceAlert.ReadCents(text, AlertKind.Price));
        Assert.Equal("160", PriceAlert.CentsText(160m, CultureInfo.GetCultureInfo(culture)));
    }

    [Fact]
    public async Task Quiet_hours_are_kept_to_the_minute_for_every_alert()
    {
        var alerts = new PriceAlerts(_preferences);
        await alerts.LoadAsync();
        Assert.Equal(QuietHours.Default, alerts.Quiet);
        Assert.Equal(QuietHours.Default, await PriceAlerts.ReadQuietAsync(_preferences));

        await alerts.SaveQuietAsync(new QuietHours(true, new TimeOnly(21, 30, 15), new TimeOnly(6, 45)));

        var kept = new QuietHours(true, new TimeOnly(21, 30), new TimeOnly(6, 45));
        Assert.Equal(kept, alerts.Quiet);
        Assert.Equal(kept, await PriceAlerts.ReadQuietAsync(_preferences));
        var again = new PriceAlerts(_preferences);
        await again.LoadAsync();
        Assert.Equal(kept, again.Quiet);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"on":true,"from":"25:00","to":"07:00"}""")]
    public async Task Quiet_hours_that_cant_be_read_are_the_default_ones(string json)
    {
        await _preferences.SetAsync(PriceAlerts.QuietKey, json);

        Assert.Equal(QuietHours.Default, await PriceAlerts.ReadQuietAsync(_preferences));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""[null,{"id":"","kind":"price","place":{},"fuel":"Régulier","cents":150},{"id":"b","kind":"price","place":null,"fuel":"Régulier","cents":150}]""")]
    [InlineData("""[{"id":"a","kind":"nope","place":{},"fuel":"Régulier","cents":150}]""")]
    public async Task Broken_alerts_are_dropped(string json)
    {
        await _preferences.SetAsync(PriceAlerts.StorageKey, json);

        Assert.Empty(await PriceAlerts.ReadAsync(_preferences));
    }

    [Fact]
    public async Task An_alert_saved_twice_or_past_the_limit_is_read_once()
    {
        var one = """{"id":"a","kind":"price","place":{"kind":"home"},"fuel":"Régulier","cents":150,"on":true}""";
        var others = string.Join(",", Enumerable.Range(0, 6).Select(i => $$"""{"id":"b{{i}}","kind":"rise","place":{},"fuel":"Super","cents":5,"on":false}"""));
        await _preferences.SetAsync(PriceAlerts.StorageKey, $"[{one},{one},{others}]");

        var read = await PriceAlerts.ReadAsync(_preferences);

        Assert.Equal(["a", "b0", "b1", "b2", "b3"], read.Select(a => a.Id));
        Assert.Equal(PlaceKind.Home, read[0].Place.Kind);
        Assert.False(read[1].On);
    }

    [Fact]
    public void Their_view_opens_only_in_a_host_that_can_post_notifications()
    {
        Assert.False(PriceAlerts.Opens(null));
        Assert.False(PriceAlerts.Opens(new Host(null)));
        Assert.True(PriceAlerts.Opens(new Host(false)));
        Assert.True(PriceAlerts.Opens(new Host(true)));
    }

    private sealed class Host(bool? notifications) : IAppHost
    {
        public string? VersionName => null;

        public string ServerName => "example.com";

        public AppRelease? NewerRelease => null;

        public AppInstallState? UpdateInstall => null;

        public AppUpdateCheckState? UpdateCheck => null;

        public WidgetFollowState? WidgetsFollow => null;

        public bool? NotificationsAllowed => notifications;

        public event Action? Changed
        {
            add { }
            remove { }
        }

        public Task InstallUpdateAsync() => Task.CompletedTask;

        public Task CheckForUpdateAsync() => Task.CompletedTask;

        public Task ChangeServerAsync() => Task.CompletedTask;

        public Task OpenWidgetsFollowAsync() => Task.CompletedTask;

        public Task RequestNotificationsAsync() => Task.CompletedTask;

        public void AlertsChanged()
        {
        }

        public void ThemeChanged(ColorTheme theme)
        {
        }
    }
}
