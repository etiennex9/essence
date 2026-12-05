# Run it

[Essence](../README.md) › [Documentation](README.md)

Requires Docker Desktop.

```bash
cp .env.example .env    # then edit the passwords
docker compose up --build
```

Compose starts `postgres`, then `migrate` (exits 0 once the schema and roles are in place), then `ingest` and `api`, and `web`.
The map is at <http://localhost:8081>. The API listens on <http://localhost:8080>; the interactive docs are at <http://localhost:8080/scalar>.
The web container also forwards `/api/` to the API (<http://localhost:8081/api/health>): that's the address the map uses.

Road distances, Best on the way and the address search need the routing and geocoding services, in the `trip` profile:

```bash
docker compose --profile trip up -d
```

On their first start they build their data into the `routing` and `geocoding` volumes: Québec's roads (a 1.2 GB download
from Geofabrik, then a couple of minutes and 3.2 GB of RAM) and the index of Québec's places (a 1.6 GB download of
Photon's dump of Canada, then about 10 minutes and 3 GB of RAM). Meanwhile Best near you estimates distances, and the
map says trips and the search will be ready soon, with how far they are; <http://localhost:8080/services> says it too.
They refresh their data every `REFRESH_DAYS` days (30). `ROUTING_PBF_URL` and `GEOCODING_DUMP_URL` in `.env` point them
at other copies of the downloads.

```bash
curl localhost:8080/health
curl localhost:8080/health/sources
curl "localhost:8080/stations/nearby?lat=45.5017&lon=-73.5673&radiusKm=3&fuel=Diesel"
curl "localhost:8080/stations/best?lat=45.5017&lon=-73.5673&fuel=Regulier"
curl "localhost:8080/trips/best?fromLat=45.5017&fromLon=-73.5673&toLat=46.8139&toLon=-71.208&fuel=Regulier&rangeKm=180"
curl "localhost:8080/places/search?q=1000%20de%20la%20gauch&lat=45.5017&lon=-73.5673&lang=fr"
curl "localhost:8080/places/reverse?lat=45.4988&lon=-73.5666"
curl localhost:8080/services
curl "localhost:8080/prices/current?fuel=Régulier&limit=5"
curl localhost:8080/imports
curl localhost:8080/hours/sources
```

Look at the data with `docker compose exec postgres psql -U essence_admin essence`, and at the raw archive with
`docker compose exec ingest ls -R /data/archive`, and at the hours sources' last downloads with
`docker compose exec ingest ls -R /data/hours`.
