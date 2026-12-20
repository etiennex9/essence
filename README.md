# Essence

**English** · [Français](README.fr.md)

Essence tells you where to fill up in Québec for less, once the drive there is counted. Every gas station in Québec has
to publish its prices with the Régie de l'énergie, which puts them all in one file every 5 minutes (nearly 2,500
stations). Essence reads it, shows the prices of regular, super and diesel on a map, in any browser and in an Android
app, and picks the station that's really worth the drive, near you or on the way. There's no account, no ads and no
tracking: Essence runs on a server of your own, or on one someone runs for you.

<p align="center">
  <img src="docs/images/best-desktop.webp" width="900"
       alt="Best near you in Trois-Rivières: the Esso 1.8 km away at 145.9 ¢/L saves $4.43 on 40 litres over the closest station, a Petro-Canada at 157.9 ¢/L">
</p>
<p align="center"><sub>Trois-Rivières on Friday, 4 December 2026, at 11:45 p.m.: the Esso 1.8 km away saves $4.43 on
a 40 L fill-up compared with the closest station, after the 3.7 km there and back.</sub></p>

## What it does

- **Best near you.** One tap ranks the stations around you by what the fill-up really costs: the price, plus the fuel
  burned getting there and back. It shows its pick, the closest and the cheapest side by side, a few others worth it,
  and what you save in dollars.
- **Best on the way.** Give it a destination (an address, Home, Work, or a spot on the map) and it ranks the stations
  along the route by what the fill-up costs, detour included, against the cheapest one right on your way. On a long
  trip, type the range your dashboard shows and it says where to stop. *Go via* hands the stop to Google Maps.
- **Prices around here.** The lowest and median price near you, against yesterday and last week, the last 24 hours, and
  when prices usually go up and when they're lowest there. Stations that are *usually cheap* are tagged, and during a
  rise, those *not up yet*.
- **Every station.** Its prices and when they changed, their history over 7, 30 or 90 days with their average if you
  like, which shows the trend under the daily rises, and its opening hours, from the brands and OpenStreetMap: when its
  brand publishes them, a station that will be closed when you get there isn't suggested. Wrong hours can be corrected
  on the device, and sent to OpenStreetMap.
- **Favorites and comparison.** Star the stations you use; compare up to 8 on one chart, by their average or their
  prices.
- **Your car, your places, your cards.** How much you buy at a stop, your consumption, the longest detour you'll take;
  Home, Work and your other places, one tap away; a Costco membership, and the cents off a litre your CAA-Québec, RBC or
  CIBC card gets at the pump, counted in the ranking.
- **The Android app.** All of the above, plus three home-screen widgets and price alerts, and it updates itself.
- **In English and French**, as your browser or phone is set.

<table>
  <tr>
    <td align="center"><img src="docs/images/best-phone.webp" width="250" alt="Best near you on a phone, in Laval: the Esso at 148.9 ¢/L saves $1.25 over the closest station"></td>
    <td align="center"><img src="docs/images/details-phone.webp" width="250" alt="A station's details: its prices, its hours and its price history over 30 days"></td>
    <td align="center"><img src="docs/images/compare-phone.webp" width="250" alt="Four Montréal stations compared over a week"></td>
  </tr>
  <tr>
    <td align="center"><sub>Best near you on a phone</sub></td>
    <td align="center"><sub>A station's prices, hours and history</sub></td>
    <td align="center"><sub>Four stations compared over a week</sub></td>
  </tr>
</table>

## How much can it save?

Real prices, read on Friday, 4 December 2026, at 11:45 p.m. (regular gasoline, *Régulier*), for the app's typical
car: 40 litres bought at a stop, 8.5 L/100 km. Prices change every few minutes; the figures below and the web
screenshots come from the same moment ([savings.json](docs/screenshots/savings.json)).

### How the saving is counted

What matters is what the whole fill-up costs: the litres you buy, plus the fuel you burn driving there and back, all at
that station's price. Essence compares that with the closest station, the one you'd stop at anyway. A farther station is
picked only if it saves at least $0.25 and its round trip takes at most 10 minutes more (the longest detour you set; 10
minutes unless you change it); one that takes longer is still listed, marked *over 10 min*. Stations whose brand says
they'll be closed when you get there are left out.

In Trois-Rivières, the closest station, a Petro-Canada 200 m away, charged 157.9 ¢/L: $63.23 for 40 L with the short
drive there and back. An Esso 1.8 km away charged 145.9 ¢/L. That's 12 ¢ less, worth $4.80 on 40 L, less about $0.37
for the extra driving, 3.7 km there and back: $58.80 in all, **$4.43 saved**.

### Near you

| Starting from | The closest station | Essence's pick | Saves |
|---|---|---|--:|
| Trois-Rivières | Petro-Canada, 157.9 ¢, 0.2 km | Esso, 145.9 ¢, 1.8 km | **$4.43** |
| Laval | Petro-Canada, 153.9 ¢, 2.1 km | Esso, 148.9 ¢, 5.2 km | **$1.25** |
| Montréal (downtown) | Esso, 163.9 ¢, 1.8 km | Petro-Canada, 160.9 ¢, 2.0 km | **$1.15** |
| Longueuil | Petro-Canada, 145.9 ¢, 1.5 km | Petro-Canada, 142.9 ¢, 4.5 km | **$0.49** |
| Gatineau | Esso, 135.3 ¢, 1.0 km | the closest is the best value | — |
| Sherbrooke | Petro-Canada, 154.9 ¢, 1.4 km | the closest is the best value | — |
| Québec City | Esso, 148.9 ¢, 0.7 km | the closest is the best value | — |
| Saguenay | Ultramar, 142.7 ¢, 0.3 km | the closest is the best value | — |

<sub>From each city's centre. Where the closest station is already the best value, Essence says so rather than send you
further.</sub>

### Why not just the cheapest?

Because the drive costs too. In Gatineau, the cheapest station around, a Petro-Canada at 135.0 ¢, was 0.3 ¢ cheaper
than the closest one, an Esso at 135.3 ¢ 1.0 km away. But it was 3.9 km away: once the fuel to get there and back is
counted, the fill-up would have cost $54.77 there against $54.25 at the closest, $0.52 *more*. Essence shows it, as
*Cheapest*, and says the closest is as good as it gets.

<p align="center"><img src="docs/images/cheapest-not-worth-it.webp" width="560"
     alt="Best near you in Gatineau: the closest station is the best value; the cheapest, 3.9 km away, costs more once the drive is counted"></p>

From downtown Montréal, the cheapest station was 21 ¢ below the closest one, but 11 km away in Longueuil, across the
river: it would have saved $6.20, for a round trip more than 10 minutes longer. Essence lists it, marked *over 10 min*,
and picks it only if you allow longer detours.

### On the way

On a trip, the saving is counted against the cheapest station right on your way, with no detour.

- **Montréal → Sherbrooke** (148 km): stopping at the Petro-Canada in Ange-Gardien, at km 59 (144.9 ¢, a 2-minute
  detour), instead of the Petro-Canada in Sherbrooke right on the way at km 134 (154.9 ¢), **saves $3.87**, detour
  included. Filling up in Longueuil, in the trip's first 10 km, would have cost $0.78 more.
- **Montréal → Québec City** (254 km): the best stop is right after leaving, at the Petro-Canada in Longueuil at km 7
  (142.9 ¢, an 8-minute detour), **$0.71** less than the Shell in Sainte-Hélène-de-Bagot right on the way at km 77
  (144.9 ¢).

<p align="center"><img src="docs/images/trip-desktop.webp" width="900"
     alt="Best on the way from Montréal to Sherbrooke: the route, the stations along it, and the stop that saves $3.87"></p>

### Same region, very different prices

The same litre of gas, on the same night, in the same region (Costco aside, as it sells to members only):

| Region | Stations | Lowest | Median | Highest | Lowest vs median, on 40 L |
|---|--:|--:|--:|--:|--:|
| Montréal | 224 | 142.9 ¢ | 157.4 ¢ | 178.9 ¢ | $5.80 |
| Laval | 70 | 145.8 ¢ | 154.4 ¢ | 170.9 ¢ | $3.44 |
| Capitale-Nationale | 212 | 148.9 ¢ | 156.9 ¢ | 201.4 ¢ | $3.20 |
| Outaouais | 95 | 135.0 ¢ | 138.4 ¢ | 165.9 ¢ | $1.36 |
| Estrie | 177 | 143.9 ¢ | 154.9 ¢ | 166.9 ¢ | $4.40 |
| Mauricie | 119 | 145.9 ¢ | 151.9 ¢ | 192.4 ¢ | $2.40 |

The cheaper stations aren't always next door, though: the 14 within 3 km of downtown Montréal were all between 160.9
and 165.9 ¢. The cheaper ones were a few kilometres out, where the drive starts to count, which is what Best near you
weighs.

<p align="center"><img src="docs/images/map-montreal.webp" width="900"
     alt="The map around downtown Montréal, each station with its price"></p>
<p align="center"><sub>The <i>C</i> at 156.9 ¢ is a Costco, for members only: Best near you leaves it out unless your settings
say you're a member.</sub></p>

### When to fill up

Prices around Montréal usually go up around midnight, and are lowest in the evening. That night, just before midnight,
the median there was 155.9 ¢ and the lowest 142.9 ¢ (13 ¢ less, $5.20 on 40 L), at a Petro-Canada in Longueuil that had
been at that price since 4:45 p.m. Best near you shows this for wherever you are:

<p align="center"><img src="docs/images/trends-card.webp" width="560"
     alt="Prices around here in Montréal: the lowest and median now, against yesterday and last week, the last 24 hours, and when prices usually go up"></p>

### What it could add up to (an estimate)

Filling up once a week, 52 times a year: at the median of the eight savings above ($0.25, counting the four cities
where the closest station was already the best), about **$13 a year**; at Trois-Rivières' $4.43, about **$230 a year**. The
real figure depends on where you'd have stopped otherwise, on your car and on the day: it's an illustration, not a
promise. On a trip, or when you time a fill-up for the evening, the difference can be larger.

## Your privacy

- **No accounts.** Your cars, places, favorites and hours corrections stay on your device (and in your phone's own
  backup, if it's on).
- **No tracking.** There are no analytics or ads in the apps. Your position goes to the Essence server you use, to rank
  the stations, and isn't kept; its web server leaves the requests that carry a location, a destination or what you
  typed out of its logs (an HTTPS proxy in front of it should be set not to log them either).
- **Elsewhere**, the map's tiles come from OpenFreeMap, which sees the area you look at; *Go* opens Google Maps; the
  Android app checks GitHub for its updates.
- If its owner turns it on, the server counts the apps' users each day: an Android installation by a random id, a
  browser by a hash that changes every day; never a name, a position or an address. See [Usage](docs/usage.md).
- An OpenStreetMap account, if you link one to send hours corrections, is yours: its key stays on your device.

## Get it

There's no public Essence: you run a server, or use one someone runs for you. Anyone with its address uses the map in
any browser, iPhone included, or the Android app.

### Run your own server

Essence runs with Docker. With [Docker Desktop](https://www.docker.com/products/docker-desktop/) (or Docker on a
server), from a copy of this repository:

```bash
cp .env.example .env    # then edit the passwords
docker compose --profile trip up -d --build
```

The map is then at <http://localhost:8081>. On their first start, the routing and the address search build their data
from OpenStreetMap: about 3 GB of downloads, some minutes, and about 6 GB of memory and 10 GB of disk while they build;
meanwhile, distances are estimated. Prices show within minutes; the price history, the usual rises and *Usually cheap*
fill in over the first days and weeks. From a phone, the map and the app need the server at an `https://` address:
[Run it](docs/run-it.md) has the details, and [Deploy](docs/deployment.md) how to run it on a NAS behind HTTPS.

### The Android app

For Android 8 or later. Download the APK from the repository's [Releases](https://github.com/etiennex9/essence/releases)
page and install it (Android asks to allow installing from your browser). On first launch, it asks which Essence server
to use, at an `https://` address (it suggests the one the release was built for); it then works like the web app, and
installs its own updates.

Its three widgets show the best station near a place, your favorite stations, and the best stop on a route you often
take; price alerts tell you when the cheapest station near a place reaches your price, or when prices there start going
up at an unusual time.

<p align="center"><img src="docs/images/widgets.webp" width="420"
     alt="The three home-screen widgets: Best near a place, Favorite stations and Best on the way"></p>
<p align="center"><img src="docs/images/alerts-phone.webp" width="300" alt="The price alerts in the app's settings"></p>

## Where the data comes from

- **Prices and stations**: the [Régie de l'énergie](https://regieessencequebec.ca/), every 5 minutes.
- **Opening hours**: the brands' own station locators, and [OpenStreetMap](https://www.openstreetmap.org/) (© its
  contributors, under the [ODbL](https://www.openstreetmap.org/copyright)).
- **Map**: [OpenFreeMap](https://openfreemap.org/) with [OpenMapTiles](https://openmaptiles.org/), map data ©
  [OpenStreetMap contributors](https://www.openstreetmap.org/copyright), drawn with MapLibre.
- **Routes and distances**: [OSRM](https://project-osrm.org/) on Québec's roads from OpenStreetMap (Geofabrik's extract).
- **Address search**: [Photon](https://photon.komoot.io/), on OpenStreetMap's places.

Essence isn't affiliated with the Régie or with any brand.

## Documentation

For running Essence, building it and working on it. Each page was a section of this README; a comment or an older link
that points to *README → Versions* (or another section) means the page of that name below.

- <a id="run-it"></a>**[Run it](docs/run-it.md)**: everything with Docker Compose, the trip services' first build, and a
  few requests to try.
- <a id="develop"></a>**[Develop](docs/development.md)**: build and test, migrations, the map with hot reload, another
  time of day.
- **[Architecture](docs/architecture.md)**: the projects and the tests.
- <a id="how-ingestion-works"></a><a id="data-rules"></a>**[How ingestion works](docs/ingestion.md)**: fetching the
  Régie's file every 5 minutes, backfilling, archiving and diffing it, and its [data rules](docs/ingestion.md#data-rules).
- <a id="opening-hours"></a>**[Opening hours](docs/opening-hours.md)**: where the hours come from, matching them to the
  stations, which ones show, and corrections sent to OpenStreetMap.
- <a id="position-corrections"></a>**[Position corrections](docs/position-corrections.md)**: the stations the Régie puts
  in the wrong place.
- **[Rewards programs](docs/rewards-programs.md)**: the discounts at the pump Best counts, and the points programs.
- <a id="api"></a><a id="api-compatibility"></a>**[API](docs/api.md)**: every endpoint, how stations are ranked, the
  trends, caching, and [API compatibility](docs/api.md#api-compatibility).
- <a id="deploy"></a><a id="rolling-out-each-push-automatically"></a><a id="routing-and-address-search"></a>**[Deploy](docs/deployment.md)**:
  the images, TrueNAS, [rolling out each push automatically](docs/deployment.md#rolling-out-each-push-automatically), and
  [routing and address search](docs/deployment.md#routing-and-address-search).
- <a id="alerts"></a>**[Alerts](docs/alerts.md)**: being told when a source keeps failing, or the app slows down.
- <a id="monitoring"></a>**[Monitoring](docs/monitoring.md)**: how the app holds up under load, in Grafana.
- <a id="openstreetmap-edits"></a>**[OpenStreetMap edits](docs/openstreetmap-edits.md)**: the OAuth application that
  lets users send hours corrections.
- <a id="usage"></a>**[Usage](docs/usage.md)**: counting who uses the apps, with no analytics in them.
- <a id="versions"></a><a id="android-app-releases"></a>**[Versions](docs/versions.md)**: date versions, changelog
  entries, release tags, and [Android app releases](docs/versions.md#android-app-releases).
- <a id="dependencies"></a>**[Dependencies](docs/dependencies.md)**: where each version is set, and Renovate's monthly
  pull requests that keep them up to date.
- <a id="configuration"></a>**[Configuration](docs/configuration.md)**: the settings and their defaults.

The web app and the Android app have their own pages ([src/Essence.Web](src/Essence.Web/README.md),
[src/Essence.Mobile](src/Essence.Mobile/README.md)), and the design plans are in [docs/plans](docs/plans). All of it:
[docs](docs/README.md).
