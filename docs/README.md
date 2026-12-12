# Documentation

[Essence](../README.md) › Documentation

What Essence does, with screenshots and real savings, is on the [main page](../README.md) ([en français](../README.fr.md)).
These pages are for running it, building it and working on it.

## Guides

| | |
|---|---|
| [Run it](run-it.md) | Start everything with Docker Compose, the trip services' first build, and a few requests to try. |
| [Develop](development.md) | Build and test, add a migration, work on the map with hot reload, another time of day. |
| [Architecture](architecture.md) | The projects and the tests, and what each one does. |
| [How ingestion works](ingestion.md) | How the Régie's file is fetched every 5 minutes, backfilled, archived and diffed, and its data rules. |
| [Opening hours](opening-hours.md) | Where the stations' hours come from, how they're matched, which ones show, and corrections. |
| [Position corrections](position-corrections.md) | The stations the Régie puts in the wrong place, how they're found and corrected. |
| [Rewards programs](rewards-programs.md) | The discounts at the pump Best counts, the points programs, and when to look at them again. |
| [API](api.md) | Every endpoint, how Best near you and Best on the way rank stations, trends, caching, and compatibility. |
| [Deploy](deployment.md) | The published images, TrueNAS, rolling out each push automatically, routing and address search. |
| [Alerts](alerts.md) | Being told when a source keeps failing, or the app slows down, with Uptime Kuma. |
| [Monitoring](monitoring.md) | How the app holds up under load, in Grafana: what runs out first, and when it needs a machine of its own. |
| [OpenStreetMap edits](openstreetmap-edits.md) | Registering the OAuth application that lets users send hours corrections. |
| [Usage](usage.md) | Counting who uses the apps without analytics in them, and the Grafana dashboard. |
| [Versions](versions.md) | Date versions, changelog entries, release tags, and the Android app's releases. |
| [Dependencies](dependencies.md) | Where each version is set, and Renovate's monthly pull requests that keep them up to date. |
| [Configuration](configuration.md) | The settings and their defaults. |

The web app and the Android app have their own pages: [src/Essence.Web](../src/Essence.Web/README.md) and
[src/Essence.Mobile](../src/Essence.Mobile/README.md). The hours sources that are specs rather than code are in
[src/Essence.Ingest/Hours/Plugins](../src/Essence.Ingest/Hours/Plugins/README.md).

## Design plans

How the big features were designed, and why, as written before they were built. The guides above say how things are
now.

- [PLAN.md](plans/PLAN.md): the ingestion, the database and the API.
- [PLAN-best-station.md](plans/PLAN-best-station.md): Best near you, Best on the way and the address search.
- [PLAN-price-trends.md](plans/PLAN-price-trends.md): the price trends, "Usually cheap" and the Android app's price alerts.

## Screenshots and figures

The main page's screenshots and savings come from [screenshots/shoot.mjs](screenshots/shoot.mjs), which reads the
figures from a running API and takes the screenshots from the web app at the same moment, so the two agree. It writes
[screenshots/savings.json](screenshots/savings.json) and the images in [images](images). To take them again, with the
web app running from this checkout (`dotnet run --project src/Essence.Web`) against an API with live data and its trip
services ready:

```bash
node docs/screenshots/shoot.mjs --wait-import
```

It needs Node 22 or later and Chrome, and uses only city centres, never anyone's home. The Android widgets and the price
alerts were taken on a phone, from a separate build of the app holding test places only.
