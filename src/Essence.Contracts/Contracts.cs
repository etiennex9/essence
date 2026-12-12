using System.Text.Json.Serialization;

namespace Essence.Contracts;

public sealed record PagedList<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total);

public sealed record StationSummary(
    long Id,
    string? Name,
    string? Brand,
    string Status,
    string Address,
    string PostalCode,
    string Region,
    double? Latitude,
    double? Longitude,
    bool IsActive);

/// <param name="PriceCents">Cents per litre; null when unavailable.</param>
public sealed record CurrentPriceDto(string Fuel, decimal? PriceCents, bool IsAvailable, DateTimeOffset Since);

/// <summary>
/// A station's opening hours, as the API chose them among its sources: Costco's own over hours written down by Essence,
/// those over Ultramar's and Shell's forecourts', then Couche-Tard's stores', then the brands' added as plugins, then
/// OpenStreetMap's (confirmed first), then other open data, and a source that's gone stale after the fresh ones.
/// </summary>
/// <param name="Rule">
/// The canonical opening_hours that Essence.Hours reads (<c>OpeningHours.Parse</c>): <c>Mo-Fr 06:00-21:30; Sa-Su
/// 06:00-20:30</c>, <c>24/7</c>. In the station's time zone.
/// </param>
/// <param name="Source">
/// Where they come from: <c>costco</c>, <c>curated</c> (written down by hand and checked by Essence), <c>circlek</c>,
/// <c>ultramar</c>, <c>shell</c>, <c>osm</c> (OpenStreetMap), or a plugin's name (<c>crevier</c>, <c>harnois</c>). Clients
/// show <paramref name="SourceLabel"/> for a source they don't know, else the source as it is.
/// </param>
/// <param name="Trusted">
/// Sure enough to leave a station that's closed out of a recommendation: a brand's hours, or Essence's, from a source that
/// isn't stale (a success within 21 days). OpenStreetMap's, other open data's, and a stale source's, are only shown.
/// </param>
/// <param name="Confirmed">The source's place is surely this station: its address, its brand's rule, or a matching postal code or house number.</param>
/// <param name="CheckedAt">When the source says the hours were last checked (or edited), if it says.</param>
/// <param name="Link">Where a person can check the hours.</param>
/// <param name="TemporarilyClosed">The source says the station is closed for now, whatever its hours.</param>
/// <param name="SourceLabel">How to name the source: "Couche-Tard", "Crevier", "Harnois Énergies". Null from an older API.</param>
/// <param name="SourceKind">
/// What the source is: <c>brand</c> (a brand's own locator), <c>curated</c> (Essence's), <c>osm</c> (OpenStreetMap) or
/// <c>open-data</c> (a government's or another's data, only shown). Null from an older API, or for a source it doesn't know.
/// </param>
public sealed record StationHours(
    string Rule,
    string Source,
    bool Trusted,
    bool Confirmed,
    DateTimeOffset? CheckedAt,
    string? Link,
    bool TemporarilyClosed = false,
    string? SourceLabel = null,
    string? SourceKind = null);

/// <param name="Hours">Its opening hours; null when no source has them (hours unknown).</param>
/// <param name="OsmElement">
/// The OpenStreetMap element the station was matched to, its hours or not: <c>node/123</c>, <c>way/456</c> or
/// <c>relation/789</c>, so the app can send a correction of its hours there. Null when none was, and from an older API.
/// </param>
/// <param name="OsmBrandDiffers">
/// That element was matched to the station by place only: on OpenStreetMap it's of another brand or none, its brand
/// likely out of date, so the app offers to set the station's brand on it too (when the station has one). False when
/// it's of the station's brand; null when there's no element, and from an older API.
/// </param>
/// <param name="OsmBrand">
/// The brand that element has on OpenStreetMap, as Essence last read it: its <c>brand</c>, else its <c>operator</c>, else
/// its <c>name</c> ("Sonic"), when some station of the feed has that brand. Null when it has none (a name of its own,
/// "Dépanneur Sonic", is no brand), when there's no element, and from an older API. An element with no <c>brand</c> tag
/// whose name is this is named after its brand: setting the station's brand renames it too.
/// </param>
public sealed record StationDetail(
    long Id,
    string? Name,
    string? Brand,
    string Status,
    string Address,
    string PostalCode,
    string Region,
    double? Latitude,
    double? Longitude,
    bool IsActive,
    DateTimeOffset FirstSeenAt,
    DateTimeOffset LastSeenAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<CurrentPriceDto> Prices,
    StationHours? Hours = null,
    string? OsmElement = null,
    bool? OsmBrandDiffers = null,
    string? OsmBrand = null);

/// <param name="Hours">Its opening hours; null when no source has them (hours unknown).</param>
public sealed record NearbyStation(
    long Id,
    string? Name,
    string? Brand,
    string Address,
    string PostalCode,
    string Region,
    double Latitude,
    double Longitude,
    double DistanceKm,
    IReadOnlyList<CurrentPriceDto> Prices,
    StationHours? Hours = null);

public sealed record PriceListing(
    long StationId,
    string? StationName,
    string? Brand,
    string Address,
    string Region,
    double? Latitude,
    double? Longitude,
    string Fuel,
    decimal? PriceCents,
    bool IsAvailable,
    DateTimeOffset Since);

/// <param name="ValidTo">Null while this is the current price.</param>
public sealed record PriceHistoryDto(string Fuel, decimal? PriceCents, bool IsAvailable, DateTimeOffset ValidFrom, DateTimeOffset? ValidTo);

public sealed record ImportDto(
    long Id,
    string Status,
    string Source,
    DateTimeOffset GeneratedAt,
    DateTimeOffset FetchedAt,
    double? DelaySeconds,
    int StationsTotal,
    int StationsAdded,
    int StationsUpdated,
    int StationsDeactivated,
    int PricesChanged,
    int Warnings,
    string Sha256,
    string? Error);

/// <summary>Where to fill up around a point (<c>/stations/best</c>), counting the gas burned getting there and back.</summary>
/// <param name="Pick">
/// The station recommended: the best value within the car's longest detour, or the closest when nothing else saves at least
/// $0.25. Null when no station has a price for the fuel.
/// </param>
/// <param name="ReferenceId">What the savings are counted against: the closest station with a price.</param>
/// <param name="Stations">The stations worth showing, lowest cost first: the pick, the closest, the cheapest and a few that save.</param>
/// <param name="RadiusKm">
/// The straight-line radius the stations were found within: the one asked for, or 25 km when it was widened. Null when none
/// within 25 km has a price, and <paramref name="Stations"/> holds the closest one at any distance.
/// </param>
/// <param name="ByRoad">Distances are by road; otherwise they're estimated (straight line × 1.3).</param>
/// <param name="LeftOut">
/// Stations left out because their trusted hours say they'll be closed when the driver gets there, or their source that
/// they're closed for now: at most 2, only those cheaper per litre than the pick, lowest fill-up cost first. Null when none
/// was, and from an older API.
/// </param>
/// <param name="Discounts">
/// The driver's discounts this answer counted (<c>discounts</c>, those still offered and known to the server), whether or not
/// a station listed takes one. Null when none was, and from an older API, which counts none.
/// </param>
public sealed record BestNearby(
    RankedStation? Pick,
    long? ReferenceId,
    long? ClosestId,
    long? CheapestId,
    IReadOnlyList<RankedStation> Stations,
    double? RadiusKm,
    bool ByRoad,
    IReadOnlyList<LeftOutStation>? LeftOut = null,
    IReadOnlyList<string>? Discounts = null);

/// <param name="PriceCents">Cents per litre of the fuel asked for, less the driver's discounts there (<paramref name="Discounts"/>).</param>
/// <param name="DistanceKm">One way, by road or estimated (<see cref="BestNearby.ByRoad"/>).</param>
/// <param name="DurationMin">One way, by road; null when distances are estimated.</param>
/// <param name="CostDollars">The fill-up with the gas burned getting there and back.</param>
/// <param name="SavesDollars">The reference's cost minus this one's; negative when it costs more.</param>
/// <param name="MembersOnly">A Costco: it sells to members only.</param>
/// <param name="OverDetourLimit">Its round trip takes longer than the closest's by more than the longest detour: not picked.</param>
/// <param name="SavingUncertain">It saves by the estimate, but not with roads twice the straight line (a river between): not picked.</param>
/// <param name="Hours">Its opening hours; null when no source has them, and from an older API.</param>
/// <param name="EtaMin">
/// How long getting there takes, one way: by road (<paramref name="DurationMin"/>), or estimated like the distance. Its
/// hours were checked at the time of the answer plus this. Null from an older API.
/// </param>
/// <param name="PostedPriceCents">
/// The price posted, when the station takes some of the driver's discounts (<c>discounts</c>): <paramref name="PriceCents"/>
/// is then that less them. Null when it takes none, and from an older API.
/// </param>
/// <param name="Discounts">The ids of the driver's discounts counted at this station (<see cref="RewardPrograms"/>); null for none.</param>
public sealed record RankedStation(
    long Id,
    string? Name,
    string? Brand,
    string Address,
    double Latitude,
    double Longitude,
    decimal PriceCents,
    double DistanceKm,
    double? DurationMin,
    decimal CostDollars,
    decimal SavesDollars,
    bool MembersOnly,
    bool OverDetourLimit,
    bool SavingUncertain,
    StationHours? Hours = null,
    double? EtaMin = null,
    decimal? PostedPriceCents = null,
    IReadOnlyList<string>? Discounts = null);

/// <summary>Where to fill up on the way to a destination (<c>/trips/best</c>), counting the gas the detour burns.</summary>
/// <param name="Path">The route to draw, simplified: [longitude, latitude] pairs from the start.</param>
/// <param name="DistanceKm">The route's length, by road.</param>
/// <param name="HalfWidthKm">How far off the route stations were looked for.</param>
/// <param name="LongTrip">At least 100 km: the range counts, when it's given.</param>
/// <param name="StopBeforeKm">
/// Where along the route the range runs out, less the spare. Null when no range counts or the trip is shorter (no stop
/// needed); 0 with <paramref name="LowFuel"/>.
/// </param>
/// <param name="LowFuel">The range less the spare reaches no station: the stations within the whole range, or else the nearest.</param>
/// <param name="Stations">The stations near the route that were measured by road, in order along it.</param>
/// <param name="PickId">
/// The station recommended: the best value within the car's longest detour, or the reference when nothing saves at least
/// $0.25. Null when no station is reachable.
/// </param>
/// <param name="ReferenceId">
/// What the savings are counted against: the cheapest reachable station on the way, or with none, the smallest detour.
/// </param>
/// <param name="ReferenceOnTheWay">The reference is on the way (a stop adds at most 1 km and 2 min); otherwise it's the smallest detour.</param>
/// <param name="BiggestSavingId">The station that saves the most, past the longest detour included; null when it's the pick.</param>
/// <param name="LeftOut">
/// Stations left out because their trusted hours say they'll be closed when the car gets there, or their source that
/// they're closed for now: at most 2, only those cheaper per litre than the pick, lowest fill-up cost first. Null when none
/// was, and from an older API.
/// </param>
/// <param name="Discounts">As <see cref="BestNearby.Discounts"/>: the driver's discounts this answer counted; null for none.</param>
public sealed record TripPlan(
    double[][] Path,
    double DistanceKm,
    double DurationMin,
    double HalfWidthKm,
    bool LongTrip,
    double? StopBeforeKm,
    bool LowFuel,
    IReadOnlyList<TripStation> Stations,
    long? PickId,
    long? ReferenceId,
    bool ReferenceOnTheWay,
    long? BiggestSavingId,
    IReadOnlyList<LeftOutStation>? LeftOut = null,
    IReadOnlyList<string>? Discounts = null);

/// <param name="PriceCents">Cents per litre of the fuel asked for, less the driver's discounts there (<paramref name="Discounts"/>).</param>
/// <param name="KmAlong">How far along the route the station is.</param>
/// <param name="DistanceKm">From the start to the station, by road.</param>
/// <param name="DetourKm">What stopping there adds to the trip; 0 when it's on the way.</param>
/// <param name="CostDollars">The fill-up with the gas the detour burns.</param>
/// <param name="SavesDollars">The reference's cost minus this one's; negative when it costs more.</param>
/// <param name="MembersOnly">A Costco: it sells to members only.</param>
/// <param name="Reachable">The range gets there (always, when no range counts).</param>
/// <param name="OverDetourLimit">Its detour takes longer than the longest detour: not picked.</param>
/// <param name="Hours">Its opening hours; null when no source has them, and from an older API.</param>
/// <param name="ToMin">From the start to the station, by road: its hours were checked at the time of the answer plus this. Null from an older API.</param>
/// <param name="PostedPriceCents">As <see cref="RankedStation.PostedPriceCents"/>: the price posted, when a discount is counted.</param>
/// <param name="Discounts">As <see cref="RankedStation.Discounts"/>.</param>
public sealed record TripStation(
    long Id,
    string? Name,
    string? Brand,
    string Address,
    double Latitude,
    double Longitude,
    decimal PriceCents,
    double KmAlong,
    double DistanceKm,
    double DetourKm,
    double DetourMin,
    decimal CostDollars,
    decimal SavesDollars,
    bool MembersOnly,
    bool Reachable,
    bool OverDetourLimit,
    StationHours? Hours = null,
    double? ToMin = null,
    decimal? PostedPriceCents = null,
    IReadOnlyList<string>? Discounts = null);

/// <summary>
/// A station Best near you or Best on the way left out (<see cref="BestNearby.LeftOut"/>, <see cref="TripPlan.LeftOut"/>):
/// its trusted hours say it'll be closed when the driver gets there, or its source that it's closed for now.
/// </summary>
/// <param name="PriceCents">
/// Cents per litre of the fuel asked for, less the driver's discounts there (<c>discounts</c>), as the pick's: cheaper than it.
/// </param>
/// <param name="Hours">The hours it was left out by.</param>
/// <param name="EtaMin">How long getting there would take, one way (from the start, on a trip): it's closed at the time of the answer plus this.</param>
public sealed record LeftOutStation(
    long Id,
    string? Name,
    string? Brand,
    string Address,
    double Latitude,
    double Longitude,
    decimal PriceCents,
    StationHours Hours,
    double EtaMin);

/// <summary>
/// How prices are moving around a point (<c>/stations/trends</c>), among the stations Best near you would look at there for
/// the fuel: their prices now, against the same time yesterday and a week ago, the last 24 hours, a rise going through
/// the area, and when prices usually go up and are lowest there.
/// </summary>
/// <param name="AsOf">"Now": the latest import's time; null before the first import, with every figure null.</param>
/// <param name="RadiusKm">As <see cref="BestNearby.RadiusKm"/>: null when the area is the closest station at any distance.</param>
/// <param name="Stations">How many stations the area has.</param>
/// <param name="Now">The area's prices now; null without any.</param>
/// <param name="Yesterday">The median now against the same time yesterday, on the area's clock; null when the data has a gap then or fewer than 3 stations had a price both times.</param>
/// <param name="LastWeek">The same, against a week ago.</param>
/// <param name="Low">The lowest price of the last 24 hours; null without one.</param>
/// <param name="Last24h">The area's lowest and median prices over the last 24 hours; null without data.</param>
/// <param name="Jump">A rise going through the area now; null when there's none, the area has fewer than 8 stations with a price, or the data is late.</param>
/// <param name="Pattern">
/// When prices usually go up and are lowest in the same area around the centre of the 1 km cell the point is in; null
/// when they follow no clear pattern, or too few days say.
/// </param>
public sealed record PriceTrends(
    string Fuel,
    DateTimeOffset? AsOf,
    double? RadiusKm,
    int Stations,
    AreaPrices? Now,
    AreaChange? Yesterday,
    AreaChange? LastWeek,
    AreaLow? Low,
    AreaSeries? Last24h,
    PriceJump? Jump,
    DailyPattern? Pattern);

/// <param name="MedianCents">The middle price, the lower of the two middle ones with an even count: always a price a station posts.</param>
/// <param name="Stations">How many stations had a price.</param>
public sealed record AreaPrices(DateTimeOffset At, decimal LowestCents, decimal MedianCents, int Stations);

/// <summary>The area's median earlier and now, among the stations that had a price both times.</summary>
/// <param name="At">The moment compared with.</param>
/// <param name="MedianCents">The median then.</param>
/// <param name="NowMedianCents">The median now, of the same stations: it can differ from <see cref="AreaPrices.MedianCents"/>.</param>
/// <param name="Stations">How many stations had a price both times.</param>
public sealed record AreaChange(DateTimeOffset At, decimal MedianCents, decimal NowMedianCents, int Stations);

/// <summary>The lowest price of the last 24 hours, prices that lasted under 20 minutes aside.</summary>
/// <param name="From">When it started, or 24 hours ago if earlier.</param>
/// <param name="To">When it ended; null while it's still the price, or when it ended during a gap in the data.</param>
/// <param name="StillNow">It's still the station's price.</param>
public sealed record AreaLow(long StationId, string? Name, string? Brand, decimal PriceCents, DateTimeOffset From, DateTimeOffset? To, bool StillNow);

/// <summary>Samples every <paramref name="StepMinutes"/> minutes, the first at <paramref name="From"/>; null where the data has a gap.</summary>
public sealed record AreaSeries(DateTimeOffset From, int StepMinutes, IReadOnlyList<decimal?> LowestCents, IReadOnlyList<decimal?> MedianCents);

/// <summary>A rise going through the area: many of its stations raising their price at about the same time.</summary>
/// <param name="Since">When it started: the moment a quarter of the area's stations (3 at least) had risen 5 ¢ or more within 3 hours.</param>
/// <param name="Until">
/// When it ends unless more stations that usually follow rise before (any station, where none is known to): 45 minutes
/// after the last of them, 3 hours after it started at most.
/// </param>
/// <param name="Raised">How many stations rose in it and are still up.</param>
/// <param name="Stations">How many stations of the area have a price.</param>
/// <param name="RiseCents">The median rise of those that rose.</param>
/// <param name="BeforeCents">The median price of those that rose, before.</param>
/// <param name="AfterCents">And now.</param>
/// <param name="NotRaised">
/// The stations that usually follow the area's rises and are still at their price from before (and changed it in the
/// last 2 days), cheapest first.
/// </param>
/// <param name="Usual">It came at about the time prices usually go up there (<see cref="DailyPattern.JumpsAround"/>, within 90 minutes).</param>
public sealed record PriceJump(
    DateTimeOffset Since,
    DateTimeOffset Until,
    int Raised,
    int Stations,
    decimal RiseCents,
    decimal BeforeCents,
    decimal AfterCents,
    IReadOnlyList<NotRaisedStation> NotRaised,
    bool Usual);

/// <param name="PriceCents">Its price when the answer was made: not up yet while its price is still this or lower.</param>
public sealed record NotRaisedStation(long Id, decimal PriceCents);

/// <summary>When prices usually go up and are lowest in the area, on its clock.</summary>
/// <param name="JumpsAround">The time of day prices usually go up, to the quarter-hour, over the last 28 days; null when not at one time often enough.</param>
/// <param name="LowestFromHour">The first hour (0–23) prices are usually lowest in, over the last 28 days; null when the day's swing is small or not regular.</param>
/// <param name="LowestToHour">
/// The hour after the last of them, on a clock that goes round: 18 and 23 for 6 to 11 p.m., 18 and 0 for 6 p.m. to
/// midnight, 22 and 1 for 10 p.m. to 1 a.m.
/// </param>
/// <param name="Days">How many of the last 28 days had enough data to say.</param>
/// <param name="CheapestDays">
/// The two days of the week prices are usually lowest, as ISO numbers (1 Monday to 7 Sunday, not .NET's DayOfWeek, where
/// Sunday is 0), over the history kept (56 days); null when not clearly, or with fewer than 6 weeks of data.
/// </param>
/// <param name="Weeks">How many weeks the days of the week were judged on.</param>
public sealed record DailyPattern(
    TimeOnly? JumpsAround,
    int? LowestFromHour,
    int? LowestToHour,
    int Days,
    IReadOnlyList<int>? CheapestDays,
    int Weeks);

/// <summary>
/// The stations whose price for the fuel is usually among the cheapest around them (<c>/stations/usually-cheap</c>): in the
/// cheapest fifth of the stations within 10 km at least 40 % of the time over the last 30 days, and not dearer than most
/// of them at the latest import.
/// </summary>
/// <param name="AsOf">
/// The latest import the history was read to, once a day; null before the first import, with no stations. Which are dear
/// now is as of the answer's <c>Last-Modified</c>.
/// </param>
/// <param name="Days">How many days of history were compared: 30, fewer on a server with a younger history.</param>
/// <param name="Ids">The stations, by id.</param>
public sealed record UsuallyCheapStations(string Fuel, DateTimeOffset? AsOf, int Days, IReadOnlyList<long> Ids);

/// <summary>A place to go to, from the address search (<c>/places/search</c>) or for a point (<c>/places/reverse</c>).</summary>
/// <param name="Label">What the place is called: "1000 Rue De La Gauchetière Ouest", "Rue Gaucher", "Laval", or a named place.</param>
/// <param name="Detail">Where it is: "Montréal, QC H3A 4W5" for an address, the town for a street, the address for a named place.</param>
/// <param name="Kind"><c>address</c>, <c>street</c>, <c>town</c> (or part of one), or <c>named</c> (a business, a park…).</param>
public sealed record PlaceSuggestion(string Label, string Detail, double Latitude, double Longitude, string Kind);

/// <summary>Whether trips and the address search are ready (<c>/services</c>), or how far their data is.</summary>
public sealed record DataServicesStatus(ServiceReadiness Routing, ServiceReadiness Geocoding);

/// <param name="State"><c>serving</c>, <c>building</c> (no data yet), <c>refreshing</c> (serving while building the next),
/// <c>starting</c> (loading its data), <c>waiting</c> (to try a failed build again, or to start its server again after it
/// stopped), or <c>unknown</c> when it doesn't say.</param>
/// <param name="Ready">It answers; also true when it doesn't say (<c>unknown</c>), so nothing is promised.</param>
/// <param name="Stage">The build's stage while there's one: <c>downloading</c>, <c>extracting</c>, <c>importing</c>…</param>
/// <param name="Percent">How far the build is, 0 to 100.</param>
/// <param name="DataDate">The date of the data served, "2026-10-27".</param>
/// <param name="LastError">What failed last (in English, for the logs and the curious), while it's still the case.</param>
/// <param name="NextAttemptAt">While <c>waiting</c>: when it tries again.</param>
public sealed record ServiceReadiness(
    string State, bool Ready, string? Stage, int? Percent, string? DataDate, string? LastError, DateTimeOffset? NextAttemptAt);

/// <summary>Where stations' opening hours come from (<c>/hours/sources</c>), and how each source's runs are going.</summary>
/// <param name="Source"><c>costco</c>, <c>curated</c>…</param>
/// <param name="LastSuccessAt">When its hours were last fetched and written, changed or not; null when never.</param>
/// <param name="LastAttemptAt">When it was last fetched, whatever came of it.</param>
/// <param name="LastStatus">What came of that: <c>succeeded</c>, <c>unchanged</c>, <c>rejected</c> (the answer looked wrong, and the last good hours kept serving) or <c>failed</c>.</param>
/// <param name="LastError">Why that failed or was rejected, in English; null when it didn't.</param>
/// <param name="ConsecutiveFailures">Failed or rejected fetches in a row since the last success.</param>
/// <param name="Stations">The stations it has hours for now.</param>
/// <param name="DataVersion">The version (SHA-256) of the download those hours come from.</param>
public sealed record HoursSourceStatus(
    string Source,
    DateTimeOffset? LastSuccessAt,
    DateTimeOffset? LastAttemptAt,
    string? LastStatus,
    string? LastError,
    int ConsecutiveFailures,
    int Stations,
    string? DataVersion);

/// <summary>
/// Whether every source the ingest reads is doing fine (<c>/health/sources</c>), for a monitor to alert on: answered with
/// 200 when they all are, 503 when one isn't.
/// </summary>
/// <param name="Status"><c>ok</c>, or <c>failing</c> when a source isn't fine or the runs can't be read.</param>
/// <param name="CheckedAt">When this was worked out.</param>
/// <param name="Sources">The feed (<c>feed</c>) first, then each hours source that has run and isn't turned off, by name.</param>
/// <param name="Reason">Null, or <c>database unreachable</c>: the runs couldn't be read, and <paramref name="Sources"/> is empty.</param>
public sealed record SourceHealthReport(
    string Status,
    DateTimeOffset CheckedAt,
    IReadOnlyList<IngestSourceHealth> Sources,
    string? Reason = null);

/// <summary>How one source the ingest reads is doing, in <see cref="SourceHealthReport"/>.</summary>
/// <param name="Source"><c>feed</c> (the Régie's prices), or an hours source: <c>costco</c>, <c>curated</c>…</param>
/// <param name="Ok">Whether it's fine: the report is <c>failing</c> as soon as one isn't.</param>
/// <param name="Reason">
/// Null when it's fine; else <c>failing</c> (an hours source failed or was rejected that many times in a row),
/// <c>stale</c> (an hours source without a success in that many days), <c>never succeeded</c> (the feed, or an hours source
/// that failed that many times since its first run), or <c>feed stale</c> (no successful import of the feed for that many
/// minutes).
/// </param>
/// <param name="ConsecutiveFailures">
/// Failed runs in a row since the last success: for an hours source, its failed or rejected fetches; for the feed, its
/// failed imports (a download that fails isn't logged as one).
/// </param>
/// <param name="LastError">The latest of those failures' error, its first line, in English; null when it hasn't failed since its last success.</param>
/// <param name="LastSuccessAt">When it last succeeded; null when it never did.</param>
/// <param name="LastAttemptAt">When it was last tried (for the feed, its latest import), whatever came of it.</param>
public sealed record IngestSourceHealth(
    string Source,
    bool Ok,
    string? Reason,
    int ConsecutiveFailures,
    string? LastError,
    DateTimeOffset? LastSuccessAt,
    DateTimeOffset? LastAttemptAt);

/// <summary>
/// What the apps need of their server's settings (<c>/client-config</c>): the Android app picks its server at run time, so
/// what differs between deployments comes from the server rather than the build.
/// </summary>
/// <param name="OsmClientId">
/// The client id of the deployment's OpenStreetMap OAuth 2 application (a public client, no secret), with which a device
/// links its own OpenStreetMap account to send its hours corrections there; null when the server has none, and editing
/// OpenStreetMap is off.
/// </param>
/// <param name="OsmAuthUrl">Where that application signs in and gets its token: <c>https://www.openstreetmap.org</c>, or OpenStreetMap's development server.</param>
/// <param name="OsmApiUrl">Where edits go: <c>https://api.openstreetmap.org</c>, or the development server's.</param>
public sealed record ClientConfig(string? OsmClientId, string OsmAuthUrl, string OsmApiUrl);

/// <summary>
/// The Android app's release this server offers (<c>/app-updates/android</c>): one of GitHub's releases, in GitHub's own
/// names, with only what the app reads, so that the app reads it as it reads GitHub's <c>releases/latest</c>.
/// </summary>
/// <param name="TagName"><c>android-2026.12.05</c>: the version name, after <c>android-</c>.</param>
/// <param name="HtmlUrl">The release's page.</param>
/// <param name="PublishedAt">When it was published on GitHub.</param>
/// <param name="Assets">Its APK alone, <c>essence-{version code}.apk</c>.</param>
public sealed record AndroidRelease(
    [property: JsonPropertyName("tag_name")] string TagName,
    [property: JsonPropertyName("html_url")] string HtmlUrl,
    [property: JsonPropertyName("published_at")] DateTimeOffset PublishedAt,
    [property: JsonPropertyName("assets")] IReadOnlyList<AndroidReleaseAsset> Assets);

/// <summary>A release's APK, as GitHub lists it.</summary>
/// <param name="BrowserDownloadUrl">Where it's downloaded from: GitHub's, never this server.</param>
/// <param name="Size">In bytes.</param>
/// <param name="Digest">GitHub's <c>sha256:&lt;hex&gt;</c> of the file; null for a file uploaded before GitHub gave them.</param>
public sealed record AndroidReleaseAsset(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("browser_download_url")] string BrowserDownloadUrl,
    [property: JsonPropertyName("size")] long Size,
    [property: JsonPropertyName("digest")] string? Digest);

/// <summary>
/// Where the Régie's feed puts stations in the wrong place (<c>/stations/positions</c>): the reviewed corrections and what
/// became of each, and the stations to review that the ingest found. The corrections, with their evidence, are also what
/// to send to the Régie.
/// </summary>
/// <param name="Corrections">Each correction of <c>curated-positions.json</c>, in the file's order.</param>
/// <param name="Candidates">The stations to review, the farthest off first; those whose correction applies are left out.</param>
/// <param name="Warnings">The file's entries left out, and why; empty when every one was read.</param>
public sealed record StationPositions(
    IReadOnlyList<PositionCorrectionDto> Corrections,
    IReadOnlyList<PositionCandidateDto> Candidates,
    IReadOnlyList<string> Warnings);

/// <summary>A point, in degrees.</summary>
public sealed record PositionPoint(double Latitude, double Longitude);

/// <summary>A reviewed correction of a station's position, and what became of it (<see cref="StationPositions.Corrections"/>).</summary>
/// <param name="StationId">The station with the correction's natural key; null when none has it any more.</param>
/// <param name="Name">The station's name, as the feed has it; null without a station.</param>
/// <param name="Address">The station's address, as the feed has it; null without a station.</param>
/// <param name="Feed">Where the Régie puts the station now; for a station gone, where it put it when the correction was reviewed.</param>
/// <param name="Corrected">Where the correction puts it.</param>
/// <param name="DistanceM">From <paramref name="Feed"/> to <paramref name="Corrected"/>.</param>
/// <param name="State">
/// <c>applied</c> (every answer gives <paramref name="Corrected"/>), <c>expired</c> (the Régie's point moved since the
/// review: it fixed or changed it, and its point is used again) or <c>station gone</c> (no active station has the natural
/// key: it left the feed, or its address changed). Those not applied can be taken out of the file.
/// </param>
/// <param name="Reviewed">The day it was reviewed, <c>2026-11-14</c>.</param>
/// <param name="Note">The evidence, as the file says it.</param>
public sealed record PositionCorrectionDto(
    long? StationId,
    string NaturalKey,
    string? Name,
    string? Address,
    PositionPoint Feed,
    PositionPoint Corrected,
    int DistanceM,
    string State,
    string Reviewed,
    string Note);

/// <summary>
/// A station whose feed point may be wrong (<see cref="StationPositions.Candidates"/>): two independent kinds of position
/// agree with each other far from it, and nothing of the station's brand is at it. Nothing moves until a person approves
/// it, by putting <paramref name="Entry"/> in <c>curated-positions.json</c>.
/// </summary>
/// <param name="Feed">Where the Régie put the station when it was found.</param>
/// <param name="Proposed">The mean of <paramref name="Evidence"/>.</param>
/// <param name="DistanceM">From <paramref name="Feed"/> to <paramref name="Proposed"/>.</param>
/// <param name="Evidence">The positions that agree.</param>
/// <param name="Entry">The correction to paste into <c>curated-positions.json</c> once checked, reviewed today.</param>
/// <param name="FoundAt">When the ingest found it: it looks again once a day.</param>
public sealed record PositionCandidateDto(
    long StationId,
    string NaturalKey,
    string? Name,
    string Address,
    string? Brand,
    PositionPoint Feed,
    PositionPoint Proposed,
    int DistanceM,
    IReadOnlyList<PositionEvidenceDto> Evidence,
    PositionEntry Entry,
    DateTimeOffset FoundAt);

/// <summary>One position of a candidate's that agrees with another kind's.</summary>
/// <param name="Kind">
/// <c>osm</c> (an OpenStreetMap fuel element at the station's address, of its brand or none), <c>locator</c> (a brand's
/// locator: the store with the number in the station's name, or one of its brand at its address) or <c>photon</c> (an
/// OpenStreetMap address for the station's, from the address search).
/// </param>
/// <param name="Ref">The element (<c>node/5312347403</c>), the locator and its store (<c>ultramar/56182</c>), or the address (<c>node/1266988689</c>).</param>
/// <param name="DistanceM">From the feed's point.</param>
public sealed record PositionEvidenceDto(string Kind, string Ref, double Latitude, double Longitude, int DistanceM);

/// <summary>An entry of <c>curated-positions.json</c>, as the file writes it.</summary>
/// <param name="Latitude">Where the station is.</param>
/// <param name="FeedLatitude">Where the Régie puts it: the correction expires once that moves.</param>
/// <param name="Reviewed">The day it was reviewed, <c>2026-11-14</c>.</param>
/// <param name="Note">The evidence, short: what agrees, and how far from the Régie's point.</param>
public sealed record PositionEntry(
    string NaturalKey,
    double Latitude,
    double Longitude,
    double FeedLatitude,
    double FeedLongitude,
    string Reviewed,
    string Note);
