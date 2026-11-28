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

    [Theory]
    [InlineData(AlertKind.Price, 159.94, 159.9)]
    [InlineData(AlertKind.Price, 12, 50)]
    [InlineData(AlertKind.Price, 999, 300)]
    [InlineData(AlertKind.Rise, 4.5, 5)]
    [InlineData(AlertKind.Rise, 0, 1)]
    [InlineData(AlertKind.Rise, 99, 30)]
    public async Task Cents_are_kept_in_range_a_tenth_for_a_price_whole_for_a_rise(AlertKind kind, double typed, double kept)
    {
        var alert = await new PriceAlerts(_preferences).AddAsync(kind, WidgetPlaceRef.You, "kerosene", (decimal)typed);

        Assert.Equal((decimal)kept, alert!.Cents);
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
        Assert.Equal([first!, second, third!], await PriceAlerts.ReadAsync(_preferences));
    }

    [Fact]
    public async Task Changing_an_alert_changes_what_its_checked_for_but_turning_it_off_doesnt()
    {
        var alerts = new PriceAlerts(_preferences);
        var alert = (await alerts.AddAsync(AlertKind.Price, new WidgetPlaceRef(PlaceKind.Home), Fuels.Default, 150m))!;

        Assert.NotEqual(alert.Condition, (alert with { Cents = 151m }).Condition);
        Assert.NotEqual(alert.Condition, (alert with { Fuel = "Diesel" }).Condition);
        Assert.NotEqual(alert.Condition, (alert with { Place = new WidgetPlaceRef(PlaceKind.Work) }).Condition);
        Assert.Equal(alert.Condition, (alert with { On = false }).Condition);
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
    }
}
