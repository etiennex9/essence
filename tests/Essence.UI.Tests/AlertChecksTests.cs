using System.Globalization;
using System.Net;
using Essence.UI.App;
using Essence.UI.App.Alerts;
using Essence.Contracts;
using Essence.UI.App.Widgets;
using Essence.UI.Resources;
using Essence.UI.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Essence.UI.Tests;

/// <summary>
/// The price alerts' background check (<see cref="AlertChecks"/>): what it asks, what it tells, and when it tells again,
/// against canned answers, on a fake clock in Montréal's time.
/// </summary>
public sealed class AlertChecksTests : IDisposable
{
    private static readonly GeoPoint HomePoint = new(45.5017, -73.5673);
    private static readonly GeoPoint WorkPoint = new(45.4995, -73.5662);

    /// <summary>A Sunday at 1:20 p.m. in Montréal.</summary>
    private static readonly DateTimeOffset Afternoon = new(2026, 11, 8, 18, 20, 0, TimeSpan.Zero);

    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
    private readonly CultureInfo _uiCulture = CultureInfo.CurrentUICulture;
    private readonly FakeTimeProvider _time = new(Afternoon);
    private readonly MemoryPreferences _preferences = new();
    private readonly Dictionary<string, Func<HttpResponseMessage>> _answers = [];
    private readonly TestHttp _http;
    private readonly AlertChecks _checks;
    private readonly PriceAlerts _alerts;

    public AlertChecksTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-CA");
        _time.SetLocalTimeZone(TimeZoneInfo.FindSystemTimeZoneById("America/Toronto"));
        _http = new TestHttp(r => _answers.TryGetValue(r.RequestUri!.PathAndQuery, out var answer) ? answer() : TestHttp.Status(HttpStatusCode.NotFound));
        var l = new StringLocalizer<Strings>(new ResourceManagerStringLocalizerFactory(
            Options.Create(new LocalizationOptions()), NullLoggerFactory.Instance));
        _checks = new AlertChecks(_preferences, new EssenceApiClient(new HttpClient(_http) { BaseAddress = new Uri("http://api.test/") }), l, _time);
        _alerts = new PriceAlerts(_preferences);
        _answers["/stations/trends"] = () => TestHttp.Status(HttpStatusCode.BadRequest);
    }

    public void Dispose()
    {
        CultureInfo.CurrentCulture = _culture;
        CultureInfo.CurrentUICulture = _uiCulture;
    }

    private static PlaceKind? Home => PlaceKind.Home;

    [Fact]
    public async Task A_price_alert_tells_once_when_the_cheapest_near_its_place_comes_down_to_it()
    {
        await SaveHomeAsync();
        var alert = await AddAsync(AlertKind.Price, Home, 160m);
        AnswerBest(HomePoint, cheapest: 2, (1, "Shell", 164.9m, 0.8), (2, "Costco", 158.9m, 2.1));

        var notice = Assert.Single(await CheckAsync());

        Assert.Equal(alert.Id, notice.AlertId);
        Assert.Equal(AlertKind.Price, notice.Kind);
        Assert.Equal("Régulier at 158.9 near Home", notice.Title);
        Assert.Equal("Costco, 2.1 km · your alert: 160.0 or less", notice.Text);
        Assert.Equal("/?station=2", notice.Tap);

        _time.Advance(TimeSpan.FromMinutes(30));
        Assert.Empty(await CheckAsync());
    }

    [Fact]
    public async Task It_tells_again_once_the_price_went_back_above_it_but_not_within_12_hours()
    {
        await SaveHomeAsync();
        await AddAsync(AlertKind.Price, Home, 160m);
        var price = 158.9m;
        _answers[BestPath(HomePoint)] = () => Best(cheapest: 2, (2, "Costco", price, 2.1));

        // Told at 9 a.m. the next day.
        _time.SetUtcNow(new DateTimeOffset(2026, 11, 9, 14, 0, 0, TimeSpan.Zero));
        Assert.Single(await CheckAsync());

        price = 161.9m;
        _time.Advance(TimeSpan.FromMinutes(30));
        Assert.Empty(await CheckAsync());

        price = 159.9m;
        _time.Advance(TimeSpan.FromMinutes(30));
        Assert.Empty(await CheckAsync());

        // 8:59 p.m., then 9 p.m.: 12 hours after it told.
        _time.SetUtcNow(new DateTimeOffset(2026, 11, 10, 1, 59, 0, TimeSpan.Zero));
        Assert.Empty(await CheckAsync());
        _time.SetUtcNow(new DateTimeOffset(2026, 11, 10, 2, 0, 0, TimeSpan.Zero));
        Assert.Equal("Régulier at 159.9 near Home", Assert.Single(await CheckAsync()).Title);
    }

    [Fact]
    public async Task Above_its_price_it_tells_nothing()
    {
        await SaveHomeAsync();
        await AddAsync(AlertKind.Price, Home, 158m);
        AnswerBest(HomePoint, cheapest: 2, (2, "Costco", 158.9m, 2.1));

        Assert.Empty(await CheckAsync());
    }

    [Fact]
    public async Task At_night_a_price_down_waits_for_7_and_is_told_only_if_its_still_down()
    {
        await SaveHomeAsync();
        await AddAsync(AlertKind.Price, Home, 160m);
        var price = 158.9m;
        _answers[BestPath(HomePoint)] = () => Best(cheapest: 2, (2, "Costco", price, 2.1));

        // 11 p.m.: nothing told, nor asked, since nothing would change.
        _time.SetUtcNow(new DateTimeOffset(2026, 11, 9, 4, 0, 0, TimeSpan.Zero));
        Assert.Empty(await CheckAsync());
        Assert.Empty(_http.Requests);

        // 7 a.m.
        _time.SetUtcNow(new DateTimeOffset(2026, 11, 9, 12, 0, 0, TimeSpan.Zero));
        Assert.Single(await CheckAsync());
    }

    [Fact]
    public async Task A_price_that_went_back_up_by_7_isnt_told()
    {
        await SaveHomeAsync();
        await AddAsync(AlertKind.Price, Home, 160m);
        _time.SetUtcNow(new DateTimeOffset(2026, 11, 9, 4, 0, 0, TimeSpan.Zero));
        AnswerBest(HomePoint, cheapest: 2, (2, "Costco", 158.9m, 2.1));
        Assert.Empty(await CheckAsync());

        _time.SetUtcNow(new DateTimeOffset(2026, 11, 9, 12, 0, 0, TimeSpan.Zero));
        AnswerBest(HomePoint, cheapest: 2, (2, "Costco", 162.9m, 2.1));
        Assert.Empty(await CheckAsync());
    }

    [Fact]
    public async Task At_night_a_price_that_told_is_still_watched_going_back_up()
    {
        await SaveHomeAsync();
        await AddAsync(AlertKind.Price, Home, 160m);
        var price = 158.9m;
        _answers[BestPath(HomePoint)] = () => Best(cheapest: 2, (2, "Costco", price, 2.1));

        // Told at 9 a.m. the next day.
        _time.SetUtcNow(new DateTimeOffset(2026, 11, 9, 14, 0, 0, TimeSpan.Zero));
        Assert.Single(await CheckAsync());

        // Back up at 11 p.m., down again by 9 a.m., 24 hours after it told.
        price = 162.9m;
        _time.SetUtcNow(new DateTimeOffset(2026, 11, 10, 4, 0, 0, TimeSpan.Zero));
        Assert.Empty(await CheckAsync());
        price = 158.9m;
        _time.SetUtcNow(new DateTimeOffset(2026, 11, 10, 14, 0, 0, TimeSpan.Zero));
        Assert.Single(await CheckAsync());
    }

    [Fact]
    public async Task Where_you_last_were_counts_for_a_day()
    {
        await _alerts.AddAsync(AlertKind.Price, WidgetPlaceRef.You, Fuels.Default, 160m);
        await LastLocation.WriteAsync(_preferences, new LastFix(WorkPoint.Latitude, WorkPoint.Longitude, 20, Afternoon.AddHours(-25)));
        AnswerBest(WorkPoint, cheapest: 2, (2, "Costco", 158.9m, 2.1));

        Assert.Empty(await CheckAsync());
        Assert.Empty(_http.Requests);

        await LastLocation.WriteAsync(_preferences, new LastFix(WorkPoint.Latitude, WorkPoint.Longitude, 20, Afternoon.AddHours(-2)));
        Assert.Equal("Régulier at 158.9 near you", Assert.Single(await CheckAsync()).Title);
    }

    [Fact]
    public async Task A_place_no_longer_saved_is_skipped()
    {
        await AddAsync(AlertKind.Price, Home, 160m);

        Assert.Empty(await CheckAsync());
        Assert.Empty(_http.Requests);
    }

    [Fact]
    public async Task Alerts_with_the_same_place_and_fuel_share_one_request_with_the_car_driven()
    {
        await SaveHomeAsync();
        await new CarProfiles(_preferences).SaveAsync(new CarProfile(CarProfiles.TypicalId, "Mazda", "Super", 45, 7.2m, 40, 15));
        // Costco as the driver says; their discounts aren't asked for: an alert's price is the pump's.
        var memberships = new Memberships(_preferences);
        await memberships.SetCostcoAsync(true);
        await memberships.SetDiscountAsync(RewardPrograms.CaaQuebec, true);
        await AddAsync(AlertKind.Price, Home, 160m);
        await AddAsync(AlertKind.Price, Home, 165m);
        _answers["/stations/best?lat=45.5017&lon=-73.5673&fuel=R%C3%A9gulier&fillL=45&per100Km=7.2&costco=true&maxDetourMin=15"] =
            () => Best(cheapest: 2, (2, "Costco", 158.9m, 2.1));

        Assert.Equal(2, (await CheckAsync()).Count);
        Assert.Single(_http.Requests);
    }

    [Fact]
    public async Task A_failed_answer_changes_nothing()
    {
        await SaveHomeAsync();
        await AddAsync(AlertKind.Price, Home, 160m);
        _answers[BestPath(HomePoint)] = () => TestHttp.Status(HttpStatusCode.InternalServerError);
        Assert.Empty(await CheckAsync());

        AnswerBest(HomePoint, cheapest: 2, (2, "Costco", 158.9m, 2.1));
        Assert.Single(await CheckAsync());
    }

    [Fact]
    public async Task An_alert_turned_off_and_on_again_starts_afresh()
    {
        await SaveHomeAsync();
        var alert = await AddAsync(AlertKind.Price, Home, 160m);
        AnswerBest(HomePoint, cheapest: 2, (2, "Costco", 158.9m, 2.1));
        Assert.Single(await CheckAsync());

        // No check sees it off: with no alert on, the app doesn't check.
        await _alerts.SaveAsync(alert with { On = false });
        await _alerts.SaveAsync(alert with { On = true });
        _time.Advance(TimeSpan.FromMinutes(30));
        Assert.Single(await CheckAsync());
    }

    [Fact]
    public async Task An_alert_deleted_and_put_back_starts_afresh()
    {
        await SaveHomeAsync();
        var alert = await AddAsync(AlertKind.Price, Home, 160m);
        AnswerBest(HomePoint, cheapest: 2, (2, "Costco", 158.9m, 2.1));
        Assert.Single(await CheckAsync());

        await _alerts.RestoreAsync((await _alerts.RemoveAsync(alert.Id))!);
        _time.Advance(TimeSpan.FromMinutes(30));
        Assert.Single(await CheckAsync());
    }

    [Fact]
    public async Task A_notice_says_what_its_alert_was_checked_for()
    {
        await SaveHomeAsync();
        var alert = await AddAsync(AlertKind.Price, Home, 160m);
        AnswerBest(HomePoint, cheapest: 2, (2, "Costco", 158.9m, 2.1));

        Assert.Equal(alert.Condition, Assert.Single(await CheckAsync()).Condition);
    }

    [Fact]
    public async Task A_named_place_since_made_home_is_asked_about_once_with_home()
    {
        var places = new SavedPlaces(_preferences);
        var mom = await places.SaveAsync(PlaceKind.Other, HomePoint, "Chez maman");
        await _alerts.AddAsync(AlertKind.Rise, WidgetPlaceRef.For(mom), Fuels.Default, 5m);
        await places.UpdateAsync(mom.Id, PlaceKind.Home, HomePoint);
        await AddAsync(AlertKind.Rise, Home, 5m);
        AnswerTrends(HomePoint, Jump(usual: false, riseCents: 10.6m));
        AnswerBest(HomePoint, cheapest: 1, (1, "Shell", 162.9m, 0.8));

        Assert.Equal("Régulier prices going up near Home", Assert.Single(await CheckAsync()).Title);
        Assert.Single(_http.Requests, r => r.RequestUri!.AbsolutePath == "/stations/best");
        Assert.Single(_http.Requests, r => r.RequestUri!.AbsolutePath == "/stations/trends" && r.RequestUri.Query.Length > 0);
    }

    [Fact]
    public async Task An_alert_changed_starts_afresh()
    {
        await SaveHomeAsync();
        var alert = await AddAsync(AlertKind.Price, Home, 160m);
        AnswerBest(HomePoint, cheapest: 2, (2, "Costco", 158.9m, 2.1));
        Assert.Single(await CheckAsync());

        await _alerts.SaveAsync(alert with { Cents = 159m });
        Assert.Single(await CheckAsync());
    }

    [Fact]
    public async Task An_unusual_rise_tells_with_the_cheapest_station_not_up_yet()
    {
        await SaveHomeAsync();
        var alert = await AddAsync(AlertKind.Rise, Home, 5m);
        AnswerTrends(HomePoint, Jump(usual: false, riseCents: 10.6m, (3, 158.9m), (4, 157.9m), (5, 156.9m)));
        // 4 is up since (its price now is dearer than when the trends saw it); 5 isn't among Best's stations.
        AnswerBest(HomePoint, cheapest: 1, (1, "Shell", 151.9m, 0.8), (3, "Ultramar", 158.9m, 1.2), (4, "Esso", 162.9m, 1.5));

        var notice = Assert.Single(await CheckAsync());

        Assert.Equal(alert.Id, notice.AlertId);
        Assert.Equal(AlertKind.Rise, notice.Kind);
        Assert.Equal("Régulier prices going up near Home", notice.Title);
        Assert.Equal("116 of 160 stations up about 11 ¢ since 1:05 p.m., at an unusual time. Ultramar is still at 158.9.", Plain(notice.Text));
        Assert.Equal("/?station=3", notice.Tap);

        // The same rise, a check later.
        _time.Advance(TimeSpan.FromMinutes(30));
        Assert.Empty(await CheckAsync());
    }

    [Fact]
    public async Task A_rise_is_as_big_as_the_card_says_it_rounding_halves_up()
    {
        await SaveHomeAsync();
        await AddAsync(AlertKind.Rise, Home, 9m);
        AnswerTrends(HomePoint, Jump(usual: false, riseCents: 8.5m));
        AnswerBest(HomePoint, cheapest: 1, (1, "Shell", 162.9m, 0.8));

        Assert.StartsWith("116 of 160 stations up about 9 ¢", Assert.Single(await CheckAsync()).Text);
        Assert.Equal(9m, AreaTrendsView.RoundedRise(new PriceJump(Afternoon, Afternoon, 1, 8, 8.5m, 150m, 158.5m, [], Usual: false)));
    }

    [Fact]
    public async Task Alerts_read_in_french()
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fr-CA");
        await SaveHomeAsync();
        await AddAsync(AlertKind.Price, Home, 160m);
        await AddAsync(AlertKind.Rise, Home, 5m);
        AnswerTrends(HomePoint, Jump(usual: false, riseCents: 10.6m, (3, 158.9m)));
        AnswerBest(HomePoint, cheapest: 2, (2, "Costco", 158.9m, 2.1), (3, "Ultramar", 158.9m, 1.2));

        var notices = await CheckAsync();

        Assert.Equal("Régulier à 158,9 près de Maison", notices[0].Title);
        Assert.Equal("Costco, 2,1 km · votre alerte : 160,0 ou moins", Plain(notices[0].Text));
        Assert.Equal("Les prix du Régulier montent près de Maison", notices[1].Title);
        Assert.Equal(
            "116 stations sur 160 ont augmenté d’environ 11 ¢ depuis 13 h 05, à un moment inhabituel. Ultramar est encore à 158,9.",
            Plain(notices[1].Text));
    }

    [Fact]
    public async Task A_rise_with_no_station_left_opens_best_near_you()
    {
        await SaveHomeAsync();
        await AddAsync(AlertKind.Rise, Home, 5m);
        AnswerTrends(HomePoint, Jump(usual: false, riseCents: 10.6m));
        AnswerBest(HomePoint, cheapest: 1, (1, "Shell", 162.9m, 0.8));

        var notice = Assert.Single(await CheckAsync());

        Assert.Equal("116 of 160 stations up about 11 ¢ since 1:05 p.m., at an unusual time.", Plain(notice.Text));
        Assert.Equal("/?view=best", notice.Tap);
    }

    [Fact]
    public async Task The_usual_rise_and_a_smaller_one_tell_nothing()
    {
        await SaveHomeAsync();
        await AddAsync(AlertKind.Rise, Home, 5m);
        AnswerTrends(HomePoint, Jump(usual: true, riseCents: 10.6m));
        Assert.Empty(await CheckAsync());

        AnswerTrends(HomePoint, Jump(usual: false, riseCents: 4.4m));
        _time.Advance(TimeSpan.FromMinutes(1));
        Assert.Empty(await CheckAsync());
    }

    [Fact]
    public async Task A_rise_is_told_of_once_for_its_place_and_fuel()
    {
        await SaveHomeAsync();
        await AddAsync(AlertKind.Rise, Home, 8m);
        var smaller = await AddAsync(AlertKind.Rise, Home, 5m);
        AnswerTrends(HomePoint, Jump(usual: false, riseCents: 10.6m));
        AnswerBest(HomePoint, cheapest: 1, (1, "Shell", 162.9m, 0.8));

        Assert.Equal(smaller.Id, Assert.Single(await CheckAsync()).AlertId);

        // A new rise, 3 hours later, is still too soon; 4 hours later it's told.
        _time.Advance(TimeSpan.FromHours(3));
        AnswerTrends(HomePoint, Jump(usual: false, riseCents: 10.6m, since: _time.GetUtcNow().AddMinutes(-15)));
        Assert.Empty(await CheckAsync());
        _time.Advance(TimeSpan.FromHours(1));
        AnswerTrends(HomePoint, Jump(usual: false, riseCents: 10.6m, since: _time.GetUtcNow().AddMinutes(-15)));
        Assert.Single(await CheckAsync());
    }

    [Fact]
    public async Task A_rise_that_ended_tells_nothing()
    {
        await SaveHomeAsync();
        await AddAsync(AlertKind.Rise, Home, 5m);
        _time.SetUtcNow(new DateTimeOffset(2026, 11, 8, 19, 31, 0, TimeSpan.Zero));
        AnswerTrends(HomePoint, Jump(usual: false, riseCents: 10.6m));

        Assert.Empty(await CheckAsync());
    }

    [Fact]
    public async Task At_night_no_rise_is_asked_about()
    {
        await SaveHomeAsync();
        await AddAsync(AlertKind.Rise, Home, 5m);
        _time.SetUtcNow(new DateTimeOffset(2026, 11, 9, 4, 0, 0, TimeSpan.Zero));

        Assert.Empty(await CheckAsync());
        Assert.Empty(_http.Requests);
    }

    [Fact]
    public async Task A_server_without_trends_is_never_sent_the_point()
    {
        await SaveHomeAsync();
        await AddAsync(AlertKind.Rise, Home, 5m);
        _answers["/stations/trends"] = () => TestHttp.Status(HttpStatusCode.NotFound);
        AnswerTrends(HomePoint, Jump(usual: false, riseCents: 10.6m));

        Assert.Empty(await CheckAsync());
        Assert.Equal("/stations/trends", Assert.Single(_http.Requests).RequestUri!.PathAndQuery);
    }

    [Fact]
    public async Task Without_an_alert_on_nothing_is_asked()
    {
        await SaveHomeAsync();
        var alert = await AddAsync(AlertKind.Rise, Home, 5m);
        await _alerts.SaveAsync(alert with { On = false });

        Assert.Empty(await CheckAsync());
        Assert.Empty(_http.Requests);
    }

    [Fact]
    public void Quiet_hours_are_from_10_pm_to_7_am_until_changed()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/Toronto");
        Assert.False(QuietHours.Default.Covers(new DateTimeOffset(2026, 11, 9, 2, 59, 0, TimeSpan.Zero), zone));
        Assert.True(QuietHours.Default.Covers(new DateTimeOffset(2026, 11, 9, 3, 0, 0, TimeSpan.Zero), zone));
        Assert.True(QuietHours.Default.Covers(new DateTimeOffset(2026, 11, 9, 11, 59, 0, TimeSpan.Zero), zone));
        Assert.False(QuietHours.Default.Covers(new DateTimeOffset(2026, 11, 9, 12, 0, 0, TimeSpan.Zero), zone));
    }

    [Theory]
    [InlineData("22:00", "07:00", "23:30", true)]
    [InlineData("22:00", "07:00", "06:59", true)]
    [InlineData("22:00", "07:00", "07:00", false)]
    [InlineData("22:00", "07:00", "21:59", false)]
    [InlineData("13:00", "14:30", "13:00", true)]
    [InlineData("13:00", "14:30", "14:29", true)]
    [InlineData("13:00", "14:30", "14:30", false)]
    [InlineData("13:00", "14:30", "03:00", false)]
    [InlineData("00:00", "06:00", "00:00", true)]
    [InlineData("08:00", "08:00", "08:00", false)]
    [InlineData("08:00", "08:00", "20:00", false)]
    public void Quiet_hours_run_from_their_start_to_their_end_past_midnight_or_not(string from, string to, string at, bool quiet)
    {
        var hours = new QuietHours(true, TimeOnly.Parse(from, CultureInfo.InvariantCulture), TimeOnly.Parse(to, CultureInfo.InvariantCulture));

        Assert.Equal(quiet, hours.Covers(TimeOnly.Parse(at, CultureInfo.InvariantCulture)));
        Assert.False((hours with { On = false }).Covers(TimeOnly.Parse(at, CultureInfo.InvariantCulture)));
    }

    [Fact]
    public async Task Quiet_hours_changed_hold_alerts_then_and_tell_when_they_end()
    {
        await SaveHomeAsync();
        await AddAsync(AlertKind.Price, Home, 160m);
        AnswerBest(HomePoint, cheapest: 2, (2, "Costco", 158.9m, 2.1));
        await _alerts.SaveQuietAsync(new QuietHours(true, new TimeOnly(13, 0), new TimeOnly(14, 0)));

        // 1:20 p.m.: held, and not asked.
        Assert.Empty(await CheckAsync());
        Assert.Empty(_http.Requests);

        // 2 p.m.: told.
        _time.SetUtcNow(new DateTimeOffset(2026, 11, 8, 19, 0, 0, TimeSpan.Zero));
        Assert.Single(await CheckAsync());
    }

    [Fact]
    public async Task Quiet_hours_moved_to_the_afternoon_let_alerts_come_at_night()
    {
        await SaveHomeAsync();
        await AddAsync(AlertKind.Price, Home, 160m);
        AnswerBest(HomePoint, cheapest: 2, (2, "Costco", 158.9m, 2.1));
        await _alerts.SaveQuietAsync(new QuietHours(true, new TimeOnly(13, 0), new TimeOnly(14, 0)));

        // 11 p.m.
        _time.SetUtcNow(new DateTimeOffset(2026, 11, 9, 4, 0, 0, TimeSpan.Zero));
        Assert.Single(await CheckAsync());
    }

    [Fact]
    public async Task Without_quiet_hours_alerts_come_at_night()
    {
        await SaveHomeAsync();
        await AddAsync(AlertKind.Price, Home, 160m);
        await AddAsync(AlertKind.Rise, Home, 5m);
        await _alerts.SaveQuietAsync(QuietHours.Default with { On = false });
        // 11 p.m., a rise going on.
        _time.SetUtcNow(new DateTimeOffset(2026, 11, 9, 4, 0, 0, TimeSpan.Zero));
        AnswerBest(HomePoint, cheapest: 2, (2, "Costco", 158.9m, 2.1));
        AnswerTrends(HomePoint, Jump(usual: false, riseCents: 10.6m, since: _time.GetUtcNow().AddMinutes(-15)));

        Assert.Equal([AlertKind.Price, AlertKind.Rise], (await CheckAsync()).Select(n => n.Kind));
    }

    [Fact]
    public void What_the_alerts_told_is_kept_per_server_and_the_alerts_shared()
    {
        Assert.Contains(AlertState.StorageKey, ServerScopedPreferences.ScopedKeys);
        Assert.DoesNotContain(PriceAlerts.StorageKey, ServerScopedPreferences.ScopedKeys);
    }

    private Task<IReadOnlyList<AlertNotice>> CheckAsync() => _checks.CheckAsync(TestContext.Current.CancellationToken);

    private async Task SaveHomeAsync() => await new SavedPlaces(_preferences).SaveAsync(PlaceKind.Home, HomePoint);

    private async Task<PriceAlert> AddAsync(AlertKind kind, PlaceKind? place, decimal cents) =>
        (await _alerts.AddAsync(kind, new WidgetPlaceRef(place), Fuels.Default, cents))!;

    private void AnswerBest(GeoPoint at, long cheapest, params (long Id, string Brand, decimal Cents, double Km)[] stations) =>
        _answers[BestPath(at)] = () => Best(cheapest, stations);

    private void AnswerTrends(GeoPoint at, string jump) =>
        _answers[string.Create(CultureInfo.InvariantCulture, $"/stations/trends?lat={at.Latitude:0.######}&lon={at.Longitude:0.######}&fuel=R%C3%A9gulier&costco=false")] =
            () => TestHttp.Json($$"""
                {"fuel":"Régulier","asOf":"2026-11-08T18:15:00Z","radiusKm":10,"stations":160,
                 "now":{"at":"2026-11-08T18:15:00Z","lowestCents":151.9,"medianCents":162.9,"stations":160},
                 "yesterday":null,"lastWeek":null,"low":null,"last24h":null,"jump":{{jump}},"pattern":null}
                """);

    /// <summary>
    /// A rise since 1:05 p.m. (18:05 UTC) unless <paramref name="since"/> says otherwise, going on 85 minutes, with the
    /// stations not up yet and their price then.
    /// </summary>
    private static string Jump(bool usual, decimal riseCents, params (long Id, decimal Cents)[] notRaised) =>
        Jump(usual, riseCents, new DateTimeOffset(2026, 11, 8, 18, 5, 0, TimeSpan.Zero), notRaised);

    private static string Jump(bool usual, decimal riseCents, DateTimeOffset since, params (long Id, decimal Cents)[] notRaised)
    {
        var held = string.Join(",", notRaised.Select(s => string.Create(CultureInfo.InvariantCulture, $$"""{"id":{{s.Id}},"priceCents":{{s.Cents}}}""")));
        return string.Create(
            CultureInfo.InvariantCulture,
            $$"""
            {"since":"{{since:O}}","until":"{{since.AddMinutes(85):O}}","raised":116,"stations":160,"riseCents":{{riseCents}},
             "beforeCents":151.9,"afterCents":162.9,"notRaised":[{{held}}],"usual":{{(usual ? "true" : "false")}}}
            """);
    }

    private static string BestPath(GeoPoint at) => string.Create(
        CultureInfo.InvariantCulture,
        $"/stations/best?lat={at.Latitude:0.######}&lon={at.Longitude:0.######}&fuel=R%C3%A9gulier&fillL=40&per100Km=8.5&costco=false&maxDetourMin=10");

    private static HttpResponseMessage Best(long cheapest, params (long Id, string Brand, decimal Cents, double Km)[] stations)
    {
        var listed = string.Join(",", stations.Select(s => string.Create(CultureInfo.InvariantCulture, $$"""
            {"id":{{s.Id}},"name":null,"brand":"{{s.Brand}}","address":"{{s.Id}} rue Principale","latitude":45.5,"longitude":-73.56,
             "priceCents":{{s.Cents}},"distanceKm":{{s.Km}},"durationMin":4,"costDollars":64.5,"savesDollars":0,
             "membersOnly":false,"overDetourLimit":false,"savingUncertain":false}
            """)));
        return TestHttp.Json($$"""
            {"pick":null,"referenceId":{{stations[0].Id}},"closestId":{{stations[0].Id}},"cheapestId":{{cheapest}},"stations":[{{listed}}],
             "radiusKm":10,"byRoad":true}
            """);
    }

    /// <summary>Plain spaces: before "p.m.", ICU writes a narrow no-break space or a plain one, depending on its version.</summary>
    private static string Plain(string text) =>
        string.Concat(text.Select(c => char.GetUnicodeCategory(c) == UnicodeCategory.SpaceSeparator ? ' ' : c));
}
