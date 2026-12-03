# Essence

Continuously ingests Québec fuel prices published by the Régie de l'énergie into PostgreSQL, serves them through a
read-only HTTP API, and shows them on a map of nearby stations.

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
- <a id="api"></a><a id="api-compatibility"></a>**[API](docs/api.md)**: every endpoint, how stations are ranked, the
  trends, caching, and [API compatibility](docs/api.md#api-compatibility).
- <a id="deploy"></a><a id="rolling-out-each-push-automatically"></a><a id="routing-and-address-search"></a>**[Deploy](docs/deployment.md)**:
  the images, TrueNAS, [rolling out each push automatically](docs/deployment.md#rolling-out-each-push-automatically), and
  [routing and address search](docs/deployment.md#routing-and-address-search).
- <a id="alerts"></a>**[Alerts](docs/alerts.md)**: being told when a source keeps failing.
- <a id="openstreetmap-edits"></a>**[OpenStreetMap edits](docs/openstreetmap-edits.md)**: the OAuth application that
  lets users send hours corrections.
- <a id="usage"></a>**[Usage](docs/usage.md)**: counting who uses the apps, with no analytics in them.
- <a id="versions"></a><a id="android-app-releases"></a>**[Versions](docs/versions.md)**: date versions, changelog
  entries, release tags, and [Android app releases](docs/versions.md#android-app-releases).
- <a id="configuration"></a>**[Configuration](docs/configuration.md)**: the settings and their defaults.
