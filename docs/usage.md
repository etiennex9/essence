# Usage

[Essence](../README.md) › [Documentation](README.md)

How many people use Essence, with no analytics in the apps: the api counts the requests it already gets, and a Grafana
of your own shows the counts, with the dashboard in [deploy/grafana-usage.json](../deploy/grafana-usage.json).

**What's counted:**

- **The Android app**, each installation per day and build. Every call to its Essence server carries a random id the
  app makes on its first run (`Essence-Install`; GitHub and OpenStreetMap never get it), beside its `User-Agent`,
  `Essence-Android/<version name> (<version code>)`. `usage_android` keeps a hash of the id, the day (Québec's) and the
  build; an installation that updates during a day counts under both builds that day. A placed widget calls the server
  every 30 minutes, and so does a price alert while notifications are allowed (one for where you are only while the app
  or a widget found you within a day), so either keeps its installation counted. A reinstall, or clearing the app's
  storage, makes a new installation. Builds from before 2026-11-22 send no id and aren't counted; GitHub's download
  counts cover them:
  `gh api "repos/etiennex9/essence/releases?per_page=100" --jq '.[] | [.tag_name, (.assets[] | select(.name | endswith(".apk")) | .download_count)] | @tsv'`
  (an update the app installs itself downloads the APK too).
- **The web app**, each browser per day, with the operating system its `User-Agent` names. Only calls made by a page's
  script count (`Sec-Fetch-Mode` `cors` or `same-origin`): monitors, health checks, scripts, crawlers and an API address
  opened in a tab send none. A browser is a hash of its address and `User-Agent`, keyed with a secret of the day
  (`usage_salts`) that is deleted the next day: the same browser is a new visitor every day, and no address can be found
  from `usage_web`, by the database's owner either.
- **Nothing else**: no path, query string, location or address is kept, and nothing about it is logged.

**How it's written.** With `ConnectionStrings:Usage` set, the api writes the new rows every 15 seconds (once per
installation or visitor and day, and once more as it stops) as the `essence_usage` role, which can add rows to the
usage tables and do nothing else: its other connection stays read-only. When the database can't be reached, up to
20,000 rows wait for the next try. The migrator creates that role when `Roles:UsagePassword` is set. Without them,
nothing is counted.

**The dashboard**, **Essence usage**, reads the database as `essence_reader`, which can't read the day's secret:

- **Android app**: active installations today and in the last 7 days, the newest build seen and the share of active
  installations on it, new installations in the last 30 days, and those gone quiet (not seen for 14 days); active
  installations per day by version (filter with **Version**), the versions in use, active installations per day, and
  new installations per week. Only releases count, whose version is the day they were built (`2026.11.18.2`):
  debug builds, pull requests' test APKs and the self-update tests' builds (`0.0.0`, `0.0.2`…) are left out.
- **Web app**: visitors today, and per day over the last 7 and 30 days; visitors per day by system, and the systems over
  the last 30 days.

Other questions go to Grafana's **Explore**, in SQL, e.g. each build's installations over 30 days:
`SELECT version, count(DISTINCT install) FROM usage_android WHERE day > current_date - 30 GROUP BY version`.

**Setting it up on TrueNAS:**

1. **The network.** Grafana runs as an app of its own, which reaches the database over a Docker network that neither
   app owns, so that either can stop or update without the other (TrueNAS stops an app with `docker compose down`,
   which removes the networks the app made). Create it once, in **System → Shell**: `sudo docker network create essence-db`.
2. **The Essence app.** In **Apps → essence → Edit**, add from [deploy/truenas.yaml](../deploy/truenas.yaml)
   `Roles__UsagePassword` to `migrate`, `ConnectionStrings__Usage` to `api` (a new password, the same in both), the
   `networks` of `postgres`, and the `networks` at the end, then **Save**. Postgres joins `essence-db` as
   `essence-postgres`; no port is published.
3. **Grafana.** **Apps → Discover Apps → Grafana → Install**. Under **Networks**, add `essence-db` with the `grafana`
   container. Optionally, under **Additional Environment Variables**, `GF_ANALYTICS_REPORTING_ENABLED` `false` and
   `GF_ANALYTICS_CHECK_FOR_UPDATES` `false`, so it doesn't call grafana.com.
4. **The data source.** In Grafana, **Connections → Data sources → Add → PostgreSQL**: host `essence-postgres:5432`,
   database `essence`, user `essence_reader` with its password, TLS **disable**. **Save & test**.
5. **The dashboard.** **Dashboards → New → Import**, upload [deploy/grafana-usage.json](../deploy/grafana-usage.json), and
   pick that data source. A newer version of the file is imported the same way, over the old one.

In Compose, set `ESSENCE_USAGE_PASSWORD` in `.env` to count, and read the tables with
`docker compose exec postgres psql -U essence_admin essence`.
