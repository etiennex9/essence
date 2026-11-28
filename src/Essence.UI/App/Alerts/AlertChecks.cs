using System.Globalization;
using Essence.Contracts;
using Essence.Hours;
using Essence.UI.App.Widgets;
using Essence.UI.Resources;
using Essence.UI.Services;
using Microsoft.Extensions.Localization;

namespace Essence.UI.App.Alerts;

/// <summary>A notification to post for an alert, ready to show.</summary>
/// <param name="AlertId">The alert it's for: a newer one for the same alert replaces it.</param>
/// <param name="Condition">
/// What the alert was checked for (<see cref="PriceAlert.Condition"/>): an alert changed, turned off or deleted since the
/// check began isn't told of.
/// </param>
/// <param name="Tap">The page's path a tap opens (MapPage's query parameters).</param>
public sealed record AlertNotice(string AlertId, string Condition, AlertKind Kind, string Title, string Text, string Tap);

/// <summary>
/// The price alerts' check, which the Android app runs in the background every 30 minutes (<see cref="PriceAlerts"/>). It
/// asks as the widgets do (<see cref="WidgetFeeds"/>): Best near you's question from the alert's place, with the car being
/// driven and the hours corrected on the device, and <c>/stations/trends</c> for rises; alerts with the same place and fuel
/// share each answer. It says what to post, in the UI's language, and remembers what it told (<see cref="AlertState"/>):
/// <list type="bullet">
/// <item>A price alert tells when the cheapest station near its place comes down to its price, once: again only after the
/// price went back above it, and not within <see cref="PriceAgainAfter"/>.</item>
/// <item>A rise alert tells of a rise going on that isn't the area's usual one (<see cref="PriceJump.Usual"/>), as big as
/// its cents at least, naming the cheapest of Best's stations that hasn't gone up yet; near the same place, not again within
/// <see cref="RiseAgainAfter"/>. A server without trends (an older one) is asked nothing more about rises.</item>
/// <item>Nothing is told at night (<see cref="IsQuiet"/>): the check at 7 tells what's still so then, a price still down or a
/// rise still going on.</item>
/// <item>Where you last were counts for <see cref="LocationKeptFor"/>: an older fix says little of where you are.</item>
/// </list>
/// </summary>
public sealed class AlertChecks(IPreferenceStore preferences, EssenceApiClient api, IStringLocalizer<Strings> l, TimeProvider time)
{
    /// <summary>A price alert tells at most this often, even when the price went back up and came down again meanwhile.</summary>
    public static readonly TimeSpan PriceAgainAfter = TimeSpan.FromHours(12);

    /// <summary>A rise lasts 3 hours at most (TrendRules.JumpLastsAtMost): one told of isn't told of again.</summary>
    public static readonly TimeSpan RiseAgainAfter = TimeSpan.FromHours(4);

    /// <summary>A fix older than this isn't where you are.</summary>
    public static readonly TimeSpan LocationKeptFor = TimeSpan.FromHours(24);

    /// <summary>Quiet nights, on the device's clock: from 10 p.m. to 7 a.m.</summary>
    public const int QuietFromHour = 22;

    public const int QuietToHour = 7;

    /// <summary>Whether <paramref name="now"/> is in the quiet night, when nothing is told.</summary>
    public static bool IsQuiet(DateTimeOffset now, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(now, zone).Hour is >= QuietFromHour or < QuietToHour;

    /// <summary>How a place is known in what the checks remember: Home and Work by their kind (<see cref="WidgetPlaceRef"/>).</summary>
    public static string PlaceKey(WidgetPlaceRef place) => place.Kind switch
    {
        PlaceKind.Home => "home",
        PlaceKind.Work => "work",
        _ when place.PlaceId is { } id => "place:" + id,
        _ => "you",
    };

    /// <summary>The alerts that share their answers, and their rise's, which is told of once.</summary>
    public static string RiseKey(WidgetPlaceRef place, string fuel) => $"{PlaceKey(place)}|{fuel}";

    /// <summary>Checks the alerts that are on: what to post now, and what's remembered for the next check.</summary>
    public async Task<IReadOnlyList<AlertNotice>> CheckAsync(CancellationToken cancellationToken)
    {
        var alerts = (await PriceAlerts.ReadAsync(preferences)).Where(a => a.On).ToList();
        var state = await AlertState.ReadAsync(preferences);
        var now = time.GetUtcNow();

        // An alert deleted or turned off forgets what it told: turned back on, it starts afresh.
        var prices = state.Prices
            .Where(p => alerts.Exists(a => a.Id == p.Key && a.Kind == AlertKind.Price))
            .ToDictionary();
        var rises = state.Rises.Where(r => now - r.Value < RiseAgainAfter).ToDictionary();
        var notices = new List<AlertNotice>();
        if (alerts.Count > 0)
        {
            var quiet = IsQuiet(now, time.LocalTimeZone);
            var cars = new CarProfiles(preferences);
            await cars.LoadAsync();
            var places = new SavedPlaces(preferences);
            await places.LoadAsync();
            var overrides = new StationHoursOverrides(preferences, time);
            await overrides.LoadAsync();
            var fix = await LastLocation.ReadAsync(preferences);

            // Nothing would be told of a rise at night, so nothing is asked. The probe first, without the point: an older
            // server's web container logs the query strings it doesn't know (as AreaTrends).
            var risesOn = !quiet && alerts.Exists(a => a.Kind == AlertKind.Rise)
                && await api.ProbeTrendsAsync(cancellationToken) is ApiError.Invalid or ApiError.None;

            // By the place as it's saved now: a named place made Home since is Home's, asked about once.
            foreach (var group in alerts.GroupBy(a => RiseKey(a.Place.Current(places), a.Fuel)))
            {
                var first = group.First();
                if (PointOf(first.Place, places, fix, now) is not { } point)
                {
                    continue;
                }

                var query = BestQuery.For(point, first.Fuel, cars.Active);
                Task<ApiResult<BestNearby>>? best = null;
                Task<ApiResult<BestNearby>> Best() => best ??= api.GetBestAsync(query, overrides.StationIds, cancellationToken);
                var name = first.Place.NameIn(places, l);

                foreach (var alert in group.Where(a => a.Kind == AlertKind.Price))
                {
                    var memo = prices.GetValueOrDefault(alert.Id) is { } kept && kept.Condition == alert.Condition
                        ? kept
                        : new PriceAlertMemo(alert.Condition, Told: false, ToldAt: null);
                    prices[alert.Id] = memo;

                    // At night a price that came down waits for 7: only an alert that told needs asking, to see whether the
                    // price went back above it.
                    if (quiet && !memo.Told)
                    {
                        continue;
                    }

                    var result = await Best();
                    if (!result.IsSuccess || result.Value is not { } nearby || Find(nearby, nearby.CheapestId) is not { } cheapest)
                    {
                        continue;
                    }

                    if (cheapest.PriceCents > alert.Cents)
                    {
                        prices[alert.Id] = memo with { Told = false };
                    }
                    else if (!memo.Told && !quiet && !(memo.ToldAt is { } at && now - at < PriceAgainAfter))
                    {
                        notices.Add(PriceNotice(alert, name, nearby, cheapest));
                        prices[alert.Id] = memo with { Told = true, ToldAt = now };
                    }
                }

                var riseAlerts = group.Where(a => a.Kind == AlertKind.Rise).ToList();
                if (!risesOn || riseAlerts.Count == 0 || rises.ContainsKey(group.Key))
                {
                    continue;
                }

                var trends = await api.GetTrendsAsync(TrendsQuery.For(query), cancellationToken);
                if (!trends.IsSuccess || trends.Value is not { Jump: { Usual: false } jump } area || !AreaTrendsView.IsGoingUp(jump, now))
                {
                    continue;
                }

                // As big as the text says: "about 5 ¢" is a 5 ¢ rise.
                var rise = AreaTrendsView.RoundedRise(jump);
                if (riseAlerts.Where(a => rise >= a.Cents).MinBy(a => a.Cents) is not { } told)
                {
                    continue;
                }

                var stations = await Best() is { IsSuccess: true, Value: { } around } ? around.Stations : [];
                notices.Add(RiseNotice(told, name, point, area, jump, stations, now));
                rises[group.Key] = now;
            }
        }

        await AlertState.WriteAsync(preferences, new AlertState { Prices = prices, Rises = rises });
        return notices;
    }

    /// <summary>Where an alert asks from: a saved place's point, or the latest fix while it's recent.</summary>
    private static GeoPoint? PointOf(WidgetPlaceRef place, SavedPlaces places, LastFix? fix, DateTimeOffset now) =>
        !place.IsYou ? place.Find(places)?.Point
        : fix is not null && now - fix.At <= LocationKeptFor ? fix.Point
        : null;

    private static RankedStation? Find(BestNearby nearby, long? id) => id is null ? null : nearby.Stations.FirstOrDefault(s => s.Id == id);

    /// <summary>"Régulier at 158.9 near Home": "Costco, 2.1 km · your alert: 160.0 or less". A tap opens the station.</summary>
    private AlertNotice PriceNotice(PriceAlert alert, string place, BestNearby nearby, RankedStation cheapest)
    {
        var culture = CultureInfo.CurrentCulture;
        var distance = l[nearby.ByRoad ? "DistanceByRoad" : "DistanceApprox", Formatting.Km(cheapest.DistanceKm, culture)];
        return new AlertNotice(
            alert.Id,
            alert.Condition,
            AlertKind.Price,
            l["AlertPriceTitle", alert.Fuel, Formatting.Price(cheapest.PriceCents, culture), place],
            l["AlertPriceText", NameOf(cheapest.Brand), distance, Formatting.Price(alert.Cents, culture)],
            string.Create(CultureInfo.InvariantCulture, $"/?station={cheapest.Id}"));
    }

    /// <summary>
    /// "Régulier prices going up near Home": "116 of 160 stations up about 11 ¢ since 2:05 p.m. Ultramar is still at 158.9." with the
    /// cheapest of Best's stations that hasn't gone up yet, which a tap opens; without one, a tap opens Best near you.
    /// </summary>
    private AlertNotice RiseNotice(
        PriceAlert alert, string place, GeoPoint point, PriceTrends trends, PriceJump jump, IReadOnlyList<RankedStation> stations, DateTimeOffset now)
    {
        var culture = CultureInfo.CurrentCulture;
        var zone = QuebecTime.ZoneFor(point.Latitude, point.Longitude);
        var text = l["AlertRiseText", jump.Raised, jump.Stations, AreaTrendsView.RoundedRise(jump).ToString("0", culture),
            Formatting.Clock(jump.Since, zone, culture, l["Midnight"])].Value;
        var holdout = stations.Where(s => AreaTrendsView.HasntGoneUp(trends, s.Id, s.PriceCents, now)).MinBy(s => s.PriceCents);
        if (holdout is not null)
        {
            text += " " + l["AlertRiseHoldout", NameOf(holdout.Brand), Formatting.Price(holdout.PriceCents, culture)];
        }

        var tap = holdout is null ? "/?view=best" : string.Create(CultureInfo.InvariantCulture, $"/?station={holdout.Id}");
        return new AlertNotice(alert.Id, alert.Condition, AlertKind.Rise, l["AlertRiseTitle", alert.Fuel, place], text, tap);
    }

    private string NameOf(string? brand) => BrandCatalog.For(brand).Name ?? l["Independent"];
}
