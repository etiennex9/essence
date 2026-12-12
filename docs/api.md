# API

[Essence](../README.md) › [Documentation](README.md)

| Endpoint | |
|---|---|
| `GET /stations?region&brand&active&q&page&pageSize` | Stations, paged. `q` searches the name, address and postal code. |
| `GET /stations/{id}` | One station with its current prices, opening hours (`hours`, null when unknown) and OpenStreetMap element (`osmElement`: `node/123`, `way/456`, `relation/789`, its hours or not; null when it wasn't matched to one), with `osmBrandDiffers` (true when it was matched by location only, being of another brand or none on OpenStreetMap; null without an element) and `osmBrand` (its brand there as the last run read it, its `brand`, else `operator`, else `name`, when a feed station has that brand: `Sonic`; null for none, or without an element). |
| `GET /stations/nearby?lat&lon&radiusKm=5&fuel&limit=20` | Active stations within a radius, closest first, with their opening hours. |
| `GET /stations/positions` | The reviewed position corrections and what became of each (`applied`, `expired`, `station gone`), and the stations the ingest found whose Régie point may be wrong, with their evidence and the entry to paste (see [Position corrections](position-corrections.md)). |
| `GET /stations/best?lat&lon&fuel&fillL=40&per100Km=8.5&costco=false&maxDetourMin=10&radiusKm=10&ignoreHours&discounts` | Where to fill up near a point: the pick, the closest, the cheapest and a few others that save, and the stations left out because they'd be closed on arrival (see below). |
| `GET /stations/trends?lat&lon&fuel&costco=false&radiusKm=10` | How prices are moving around a point, among the stations Best near you would look at: the lowest and median now, against the same time yesterday and a week ago, the lowest of the last 24 hours, every 15 minutes of them, a rise going through the area with the stations that usually follow and haven't gone up yet, and when prices usually go up and are lowest there (see below). |
| `GET /stations/usually-cheap?fuel` | The stations whose price for the fuel is usually among the cheapest around them, by id (see below). |
| `GET /trips/best?fromLat&fromLon&toLat&toLon&fuel&fillL=40&per100Km=8.5&costco=false&maxDetourMin=10&rangeKm&spareKm=30&ignoreHours&discounts` | Where to fill up on the way to a destination: the route, where to stop, the stations along it ranked by detour, and those left out because they'd be closed on arrival (see below). |
| `GET /places/search?q&lat&lon&lang=fr` | Places in Québec matching what was typed, at most 5, those near `lat`,`lon` first (see below). |
| `GET /places/reverse?lat&lon&lang=fr` | What a point in Québec is called: the nearest address, street or named place. |
| `GET /services` | Whether trips and the address search are ready, how far their data is (`state`, `stage`, `percent`), or when a failed build tries again (`lastError`, `nextAttemptAt`). 60 a minute per client IP, apart from the rest. |
| `GET /stations/{id}/prices?fuel&from&to` | Price history overlapping a range (default: the last 30 days). |
| `GET /prices/current?fuel&region&brand&sort=price&includeUnavailable&limit=50` | Current prices, cheapest first. |
| `GET /imports?limit=20` | Recent imports with their statistics and `source` (`feed` or `xlsx`). |
| `GET /hours/sources` | Each source of stations' opening hours: its last success and attempt, what came of it and why, its failures in a row, how many stations it has hours for, and the version of its data (see [Opening hours](opening-hours.md)). |
| `GET /client-config` | What the apps need of the deployment's settings: its OpenStreetMap application's client id (`osmClientId`, null when editing OpenStreetMap is off), and where it signs in and edits (`osmAuthUrl`, `osmApiUrl`). The Android app picks its server at run time, so it reads them here. See [OpenStreetMap edits](openstreetmap-edits.md). |
| `GET /app-updates/android?repository` | The Android app's release to update to, in GitHub's own names (`tag_name`, `html_url`, `published_at`, `assets` with the APK's `name`, `browser_download_url`, `size` and `digest`): the newest of the repository's releases once it has been out `AndroidUpdates:HoldMinutes` (10), else the one before. 404 when `repository` (the app's `owner/name`) isn't this server's, or it follows none; 503 before GitHub first answered. The app then asks GitHub. See [Updates through the server](../src/Essence.Mobile/README.md#updates-through-the-server). |
| `GET /health` | 200 when the database answers and the last successful import is under 15 min old, else 503. A routing or geocoding server that doesn't answer, or whose data is being built, makes it `Degraded`, still 200, with the build's stage and percent; so does an hours source without a success in 21 days, with each source's last success. |
| `GET /health/sources` | For a monitor to alert on ([Alerts](alerts.md)): 200 when every source the ingest reads is fine, 503 when one isn't (the feed without a successful import in 15 min; an hours source after 3 failed or rejected runs in a row, or without a success in 21 days), or the database can't be read (`reason`: `database unreachable`). Each source with `ok`, `reason`, `consecutiveFailures`, `lastError`, `lastSuccessAt` and `lastAttemptAt`. Routing and geocoding don't count. HEAD gives the status alone. |

`/stations/best` ranks the operating stations with an available price for the fuel (Costco only with `costco=true`: it
sells to members only) by what the fill-up costs once the drive there and back is counted: price ÷ 100 × (fill + km there
and back × L/100 km ÷ 100), to the cent. Savings are counted against the closest station. A farther one is picked only if
it saves at least $0.25 and its round trip takes at most `maxDetourMin` longer than the closest's; the others stay
listed, with the reason. Distances and minutes are by road, from the routing service: the 10 nearest stations and every
one cheaper than one of them, at most 200. When the routing service is down, or the point is more than 1 km from a road,
they're estimated instead (`byRoad` false: straight line × 1.3, driven at 40 km/h), and a farther station must also save
with roads twice the straight line. It looks within `radiusKm`, widened to 25 km with fewer than 5 stations, else returns
the closest priced station at any distance. It ranks a copy of every active station and its current prices, kept in
memory and loaded once per import. The rules are in `src/Essence.Ranking`.

`/trips/best` routes from the start to the destination, then looks at the stations within `maxDetourMin` × 0.5 km of the
route (between 1 and 8 km), at most 100: in each 10 km stretch the two closest to the route and the three cheapest (on a
long route, as many of them as 100 allow, the closest and the cheapest of each stretch first), then the cheapest of the
rest. Each is measured by road, start → station → destination, and its detour (what stopping adds
to the trip) counts in its cost. The reference is the cheapest station on the way (a stop that adds at most 1 km and
2 min), or with none, the smallest detour; the pick is the lowest cost within `maxDetourMin`, if it saves at least
$0.25; the biggest saving is shown too when it's another station. On trips of 100 km or more, `rangeKm` (what the
dashboard says is left) less `spareKm` says which stations the car reaches and where to stop (`stopBeforeKm`); when that
reaches no station, `lowFuel` is set and the whole range counts, or else the nearest station. Québec only: a destination
outside Québec's boundary (OpenStreetMap's, simplified to 20 m along the inhabited borders; `QuebecBoundary.txt`), a start
outside its box, or either more than 1 km from a road gets a 422 that says which (`point`: `from` or `to`), and so does a
trip with no route; 503 when the routing service is down. The start is only checked against the box: a driver just
across the border still gets the stations on the way into Québec. Stations snap to their own road: the car profile
leaves autoroutes out, so a station on a service road beside one gets its real detour.

Both leave out, before ranking, the stations that will be closed when the driver gets there (see [On arrival](opening-hours.md#on-arrival) in
[Opening hours](opening-hours.md)): at now plus `etaMin` (one way, by road or estimated) for `/stations/best`, now plus
`toMin` (from the start, by road) for `/trips/best`; each station carries its `hours` and that time. `leftOut` lists at
most 2 of those left out, only those cheaper per litre than the pick, lowest fill-up cost first, each with its `hours`
and `etaMin`; it's null when none was. `ignoreHours` takes the ids of stations whose hours the device corrected (at most
50, separated by commas): they're never left out for the server's hours.

Both take `discounts`: the ids of the discounts at the pump the driver has (`caa-quebec`, `rbc-petro-points`,
`cibc-journie`; see [Rewards programs](rewards-programs.md)), separated by commas. A station that takes one is ranked at
its price less the discount: its `priceCents` is that price, `postedPriceCents` the one posted, and `discounts` the ids
counted (both null where none is, as from an older API). The answer's `discounts` lists those counted at all (known to the
server and still offered), null for none, so a client can say which it counted. The closest, the cheapest and the left out
are by that price too.
An id the server doesn't know is skipped, so a newer app can name one an older server hasn't heard of; more than 16 get
400. A discount past its last day (in Québec) isn't counted.

`/stations/trends` reads the price history of the last 56 days, kept in memory like the stations (about 13 MB, loaded
in about a second at the first request, then each import adds its rows): it doesn't grow with the number of requests.
A price that lasted under 20 minutes doesn't count (a correction), and only moments within 10 minutes of an import do:
a gap in the data gives null rather than a guess, and the changes an import brings after a gap are never counted as
moves at that moment. `yesterday` and `lastWeek` compare the median at the same time of day on the area's clock, among
the stations priced both times. `jump` is a rise going through the area: a quarter of the stations with a price (3 at
least, of 8 at least) up 5 ¢ or more within 3 hours, each against its low of the 4 hours before. It ends 45 minutes
after the last rise of a station that usually follows the area's rises (one that joined 60 % of at least 8 of them in
the last 28 days; of any station where none is known to), 3 hours after it started at most, and a new one can start
after it; `notRaised` lists the followers that haven't risen, still within 1 ¢ of their low and with a price changed in
the last 2 days, with their price then, and `usual` says the rise came within 90 minutes of when they usually do.
`pattern` says when the rises usually come and the hours prices are usually lowest (over the last 28 days), and the two
days of the week they're usually lowest (over the history kept, 6 weeks at least), each only when the data says it
clearly. It's that of the same area around the centre of the 1 km cell the point is in, computed once a day per cell
and cached: the costly part, 50–130 ms the first time a cell is asked for in a day, a few milliseconds after (a 5-minute
load test at 18 requests a second: p95 26 ms, memory flat). The rules and the figures they were set on are in
[`docs/plans/PLAN-price-trends.md`](plans/PLAN-price-trends.md) and `TrendRules`.

`/stations/usually-cheap` reads the same history: every half-hour of the last 30 days that the data covers, each
operating station's price is ranked among the operating stations' within 10 km (Costco aside, as members only; those at
the same price count half), when 4 of them at least had one, and the station is usually cheap when it was in the
cheapest fifth at 40 % of those moments, with a week of them at least. That's 12–14 % of the stations around Montréal,
Gatineau and Québec City in production, and fewer where prices are all alike. It's computed once a day for each fuel,
about 0.3 s for all of Québec, the first time it's asked; the next day's answer is computed in the background while the
last is served. At each request, a usually cheap station is left out while it's dear: at the latest import, more of
those neighbours with a price were cheaper than dearer (4 at least). Around Montréal the stations that go up at
midnight are often still 10 ¢ dearer than the late ones the next morning, and "Usually cheap" beside such a price said
the opposite of the price.

`/places/search` finds addresses, streets, towns and named places in an index of Québec's places from OpenStreetMap
(Photon, in the geocoding container), within Québec's box and near `lat`,`lon` when they're given; places whose province
isn't Québec are dropped, each place comes once (a long street's stretches in one town are one), and a business found
only by its address comes after the address. `q` takes 3 to 100 characters; `lang` is `fr` or `en`. `/places/reverse`
answers 422 for a point outside Québec's boundary (known without Photon), 404 when nothing with an address is within
1 km, else the nearest address within 100 m, or the nearest street or named place. Both answer 503 when Photon is down;
they wait 1.5 s for it, without retrying.

While the routing data or the address index is built (or loaded, after a refresh), the API reads the containers'
progress (`:9090/status`, asked every 5 seconds in the background) instead of calling them: `/stations/best`
estimates, and `/trips/best` and `/places/*` answer 503 with `service`, `state`, `stage`, `percent`, `lastError` and
`nextAttemptAt` in the problem, as `/services` says them. A container whose status can't be had is called as before.

`/stations/{id}`, `/stations/nearby`, `/stations/best`, `/stations/trends`, `/stations/usually-cheap` and `/trips/best` send `Last-Modified`: when the latest import was fetched. The map refreshes its prices
about 5 min 20 s after that time, which is when the next import should be in, and more often while that import is late. A request
whose `If-Modified-Since` is still current gets a 304, unless the hours changed after it: they change apart from the
feed, so `Last-Modified` stays the feed's, but the latest hours run (one that changed rows, or any success, which can end
a stale spell) and the latest moment a source went stale, rounded up to the second, must be no newer either. Nor may the
moment the position corrections that apply last changed, which a start counts as: a new image may bring new ones.
`/stations/best`, `/stations/trends`, `/stations/usually-cheap` and `/trips/best` depend on the time too (a station
closing, a rise ending, or a new day's usually cheap stations change them with no new data): they give no 304 once the
latest import is more than 10 minutes old.

`hours`, on `/stations/{id}`, `/stations/nearby`, and the stations of `/stations/best`, `/trips/best` and their
`leftOut`, is the station's opening hours: `rule`, in OpenStreetMap's `opening_hours` as `Essence.Hours` writes it
(`Mo-Fr 06:00-21:30; Sa-Su 06:00-20:30`, `24/7`) and in the station's time zone; `source` (`costco`, `curated`,
`circlek`, `ultramar`, `shell` or `osm`; a client shows one it doesn't know as it is); `trusted` and `confirmed` (see
[Opening hours](opening-hours.md)); `checkedAt`, when the source says they were last checked; `link`, where to check them;
and `temporarilyClosed`.

Fuel names accept or omit accents (`Regulier` = `Régulier`). Errors are ProblemDetails. Requests are rate limited per client IP
(`RateLimiting:PermitLimit` per `RateLimiting:WindowSeconds`, 120/60 s by default); `/places/` has a window of its own
(`RateLimiting:Search:PermitLimit` per `RateLimiting:Search:WindowSeconds`, 60/60 s), so typing doesn't eat the rest.
`/health`, `/health/sources` and `/alive` aren't limited, so that a monitor never reads a 429 as the app failing, and are
left out of the load's figures. Those figures, `/metrics` and `/health/load`, are on another port, which the web container
doesn't forward ([Monitoring](monitoring.md)). The `X-Forwarded-For`, `-Proto` and `-Prefix`
headers are trusted from private networks only, where the web container that forwards `/api/` lives; that container in turn
takes the client's address from a reverse proxy on a private network. Allowed CORS origins come from `Cors:AllowedOrigins`:
in Compose, `CORS_ORIGIN` from `.env`. The web container needs none, since the map calls the API through its own `/api/`.
With `ConnectionStrings:Usage` set, the API counts which installations of the Android app and which browsers call it,
per day ([Usage](usage.md)).

## API compatibility

The web app always runs the UI its server serves, but an installed Android app runs the UI it was built with against the
live API, for as long as it isn't updated, and a newer app may meet an older self-hosted API. So the API's contract (its
paths, parameters and answers, `src/Essence.Contracts`) only grows:

- **Allowed:** new endpoints; new optional parameters whose default keeps the old behaviour; new response fields that are
  nullable or have a default.
- **Never:** removing or renaming a field or a parameter; changing its type, unit or meaning; making a parameter
  required; narrowing the range a parameter accepts.
- **Clients** tolerate values they don't know in enum-like strings (a fuel, a `state`, a reason): they show them as they
  are or leave them out, and don't fail.
- **A breaking change** gets a new path, and the old one keeps answering as before while installed apps use it.
- **To retire old apps**, the API can answer `426 Upgrade Required` to their `User-Agent`,
  `Essence-Android/<version name> (<version code>)` (e.g. `Essence-Android/2026.11.07.2 (449482)`): the app then asks to be
  updated. Compare the version code, which grows with every build; a version name can have a fourth part.
