# Alerts

[Essence](../README.md) › [Documentation](README.md)

To be told when a source the ingest reads keeps failing, or the app slows down under load
([below](#when-the-app-slows-down)), the app decides and a monitor sends the alert:
[Uptime Kuma](https://github.com/louislam/uptime-kuma), a self-hosted app in TrueNAS's catalog, asks the api every few
minutes and notifies you when the answer turns bad, then again when it's good. Essence keeps no notification secrets,
and a monitor apart from the app can also tell when the app itself is down.

**What it asks.** `/api/health/sources` answers 200 while every source is fine, and 503 as soon as one isn't, with
each source's state (`source`, `ok`, `reason`, `consecutiveFailures`, `lastError`'s first line, `lastSuccessAt`,
`lastAttemptAt`):

- **The feed** (`feed`) fails when no import has succeeded in `Health:MaxImportAgeMinutes` (15 minutes, about 3 of the
  Régie's versions in a row), as `/health` does: `feed stale`, or `never succeeded`.
- **Each hours source** that has run and isn't turned off fails after `Health:HoursAlertAfterFailures` (3) failed or
  rejected runs in a row (`failing`, or `never succeeded` for one that never had a success): with the retries after
  15 minutes and 1 hour, about 1¼ hours after its weekly run went wrong. An `unchanged` run is a success, so it clears
  the count; a `rematched` one fetched nothing, so it neither counts nor clears. A source also fails when it has had no
  success in `Health:HoursStaleAfterDays` (21) days though it ran before (`stale`): it stopped running, as all of them do
  with `Hours:Enabled` `false` (turn them off one by one instead, `Hours:<Source>:Enabled`, to stop checking them).
- **A source clears at its next success**, and Uptime Kuma then says it's up again.
- **When the database can't be read**, it's a 503 with `reason` `database unreachable` and no sources; the error itself
  only goes to the api's log.
- **It's apart from `/health`**, whose routing and geocoding checks are `Degraded` while they build their data, so a
  build never alerts, **and from `/alive`**, which the containers' healthchecks ask, so a failing source never restarts
  anything. It isn't rate limited, and answers HEAD with the status alone.

**Setting it up on TrueNAS:**

1. **Apps → Discover Apps**, find **Uptime Kuma**, and install it. Open it from **Apps** (**Web UI**) and create its
   account.
2. **Add New Monitor**:
   - **Monitor Type**: **HTTP(s)**
   - **Friendly Name**: `Essence sources`
   - **URL**: `http://<nas-address>:<web port>/api/health/sources`, the web container's port (30180 in
     [deploy/truenas.yaml](../deploy/truenas.yaml)). The NAS's own address rather than the public one, so that the reverse
     proxy being down doesn't look like a source failing.
   - **Heartbeat Interval**: `300` (every 5 minutes).
   - **Retries**: `2`, and **Heartbeat Retry Interval**: `60`, set after the interval, since Uptime Kuma changes the
     retry interval along with it when they were equal. The app's wait for 3 failures in a row only covers the
     sources: each deploy stops and starts the whole app (the autodeploy redeploys every push), and a check that lands
     then gets no answer, a 502, or a 503 `database unreachable` while postgres comes back. Two retries a minute apart
     ride that out (Uptime Kuma shows the monitor as pending and notifies nobody), and hold a real alert back by only
     2 minutes.
   - **Accepted Status Codes** (under **Advanced**): `200-299`, the default.
3. Under **Notifications**, **Setup Notification**, and pick how to be told: **ntfy** for push notifications on Android
   (install ntfy's app, subscribe to a topic named so that nobody would guess it, since anyone can read a topic on
   ntfy.sh, and give Uptime Kuma the same server and topic), or email (SMTP), Telegram, Discord, and many others.
   **Test** sends one; **Save**. The alert gives the status code: `/api/health/sources` says which source fails and why.
4. Optionally, a second **HTTP(s)** monitor on the public `https://<your domain>/api/alive`, which answers 200 whenever
   the api does through the web container: it tells when the app or the reverse proxy is down. Give it the same
   **Retries** (`2`) and **Heartbeat Retry Interval** (`60`), since it also gets a 502 while a deploy restarts the app.

Uptime Kuma on the same NAS can't tell you that the NAS itself is down: that takes a monitor that runs elsewhere (on
another machine, or a hosted uptime service) on that public `/api/alive`.

## When the app slows down

To be told when users start to feel the load, as more people use the app: the api's `/health/load`
([Monitoring](monitoring.md)) answers 503 when, over the last 5 minutes, 1 request in 20 took over a second (`slow`), over
5 % ended in a server error (`server errors`), or over 5 % were turned away by a rate limit (`rate limited`). It's on the
api's metrics port, which the reverse proxy doesn't serve. **Add New Monitor**:

- **Monitor Type**: **HTTP(s)**
- **Friendly Name**: `Essence load`
- **URL**: `http://<nas-address>:30181/health/load`, the api's metrics port in [deploy/truenas.yaml](../deploy/truenas.yaml)
  (step 1 of [Monitoring's setup](monitoring.md#setting-it-up-on-truenas)).
- **Heartbeat Interval**: `60`; **Retries**: `2`, and **Heartbeat Retry Interval**: `60`, set after the interval. The
  5-minute window already smooths a burst; the retries ride out a deploy, after which the window starts empty.
- **Accepted Status Codes**: `200-299`, the default; and the same notification as above.

The alert gives the status code; `/health/load` says which rule broke and the figures behind it, and Grafana's **Essence
load** dashboard what ran out ([Reading the dashboard](monitoring.md#reading-the-dashboard)).
