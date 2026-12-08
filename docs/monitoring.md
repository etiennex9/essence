# Monitoring

[Essence](../README.md) › [Documentation](README.md)

How the app holds up as more people use it, and whether it needs optimizing or a machine of its own: the api says how it
behaves, [Prometheus](https://prometheus.io) keeps it, a Grafana dashboard shows it
([deploy/grafana-load.json](../deploy/grafana-load.json)), and Uptime Kuma tells you when users start to feel it
([Alerts](alerts.md#when-the-app-slows-down)). All three are apps of your own, as for the [usage counts](usage.md):
Essence sends nothing anywhere.

**Where.** On a port of the api's own: 9464 in its container (`Metrics:Port`, 0 turns it off), published as 30182 in
[deploy/truenas.yaml](../deploy/truenas.yaml) and as 9464 in Compose (`METRICS_PORT`). Only `/metrics` and `/health/load`
answer there, and the web container never forwards that port: neither is on the public address, `/api/metrics` and
`/api/health/load` don't exist, and the reverse proxy must never point at 30182. Requests to the monitors' endpoints
(`/health`, `/health/sources`, `/alive`, and that port's own) are left out of every figure: a monitor asking isn't the load.

**`/metrics`**, in Prometheus's format: .NET's and Npgsql's own figures, nothing the api computes itself.

- **Requests** (`http_server_request_duration_seconds`): how many, and how long they took, by route (its template,
  `/stations/{id}`), status and app (`essence_client`: `android` for the Android app, its widgets and price alerts
  included; `web` for the web app's pages; `other` for scripts, crawlers and an address opened in a tab). No path, query
  string, position or address is in any figure. Also those being answered (`http_server_active_requests`), the
  connections open and waiting (`kestrel_*`), the rate limits' answers by limit (`aspnetcore_rate_limiting_requests_total`)
  and the exceptions answered with a 500.
- **The process**: CPU time (`dotnet_process_cpu_time_seconds_total`, out of `dotnet_process_cpu_count` CPUs), memory,
  garbage collections and their pauses, the thread pool's queue and threads, lock contention.
- **The database**: connections in use, idle and waited for, queries' durations, failures and timeouts, by connection
  (`db_client_connection_pool_name`, its connection string without the password: `essence_reader` for the answers,
  `essence_usage` for the usage counts).
- **The calls the api makes** (`http_client_request_duration_seconds` by `server_address`): to routing (OSRM), the address
  search (Photon) and GitHub.

**`/health/load`**, for Uptime Kuma: the last 5 minutes of requests (`Health:Load:WindowMinutes`), kept in memory, and
whether they went well. It answers 200 with `status` `ok`, or 503 with `failing` and the rules broken in `reasons`:

- `slow`: 1 request in 20 took over 1 s (p95 over `Health:Load:MaxP95Milliseconds`, 1000).
- `server errors`: over 5 % ended in a 5xx (`Health:Load:MaxServerErrorPercent`). Not a 503, which is the api saying
  that routing or the address search isn't ready, as while they build their data.
- `rate limited`: over 5 % got a 429 (`Health:Load:MaxRejectedPercent`).

Under 30 requests in the window (`Health:Load:MinRequests`), it's never failing: a few slow ones while it's quiet aren't a
load. A limit set to 0 turns its rule off. It also says the window's figures, judged or not:

```json
{"status":"ok","reasons":[],"checkedAt":"2026-12-07T18:13:58Z","windowMinutes":3.9,"requests":36280,
 "requestsPerMinute":9367.1,"p50Milliseconds":2.9,"p95Milliseconds":23.6,"p99Milliseconds":97,"serverErrorPercent":0,
 "rejectedPercent":1.1,"cpuPercent":1.3,"cpuCount":24,"workingSetMegabytes":259.2,"gcHeapMegabytes":40.3,
 "threadPoolQueue":0,"threadPoolQueueMax":0,"threadPoolThreads":7}
```

Its durations are the same as `/metrics`'s, in the same buckets, so the two agree. `cpuPercent` is the api's share of the
CPUs it may use over the window; `threadPoolQueueMax` the most work seen waiting for a thread, looked at every 10 seconds.
HEAD gives the status alone. It restarts empty with the api.

## Setting it up on TrueNAS

1. **The api's port.** In **Apps → essence → Edit**, add the api's `ports` from
   [deploy/truenas.yaml](../deploy/truenas.yaml) (`30182:9464`, another host port if that one's taken), then **Save**.
   From a computer at home, `http://<NAS address>:30182/health/load` answers.
2. **Prometheus.** **Apps → Discover Apps → Prometheus → Install**:
   - **Retention Time**: `90d`. The app keeps 1 day by default; Essence's figures take roughly 10 MB a day (about 1,000
     series every 15 seconds), so 90 days is about 1 GB.
   - **Storage**: the config and the data as host paths, following your apps' layout, e.g.
     `/mnt/POOL/apps/prometheus/config` and `/mnt/POOL/apps/prometheus/data`, created first and owned by the app's user,
     568 (`apps`), or with **Automatic Permissions** ticked.
   - **Install**. It starts with an empty `prometheus.yml` in its config folder, and reads nothing yet.
   - Put [deploy/prometheus.yml](../deploy/prometheus.yml) in its place (over a share, or **System → Shell** with
     `sudo nano /mnt/POOL/apps/prometheus/config/prometheus.yml`), with `<NAS address>` replaced, and restart the app
     (**Apps → prometheus → Stop**, then **Start**). In its web UI (**Web UI**, port 30104 by default), **Status → Target
     health** shows `essence` up.
3. **Grafana** (the one of the [usage counts](usage.md)). **Connections → Data sources → Add → Prometheus**, URL
   `http://<NAS address>:30104` (Prometheus's port), **Save & test**. Then **Dashboards → New → Import**, upload
   [deploy/grafana-load.json](../deploy/grafana-load.json), and pick that data source. A newer version of the file is
   imported the same way, over the old one.
4. **Uptime Kuma**, to be told when it slows down: [Alerts](alerts.md#when-the-app-slows-down).

In Compose, the api publishes 9464 (`METRICS_PORT` in `.env`): a Prometheus of your own reads
`http://localhost:9464/metrics`.

## Reading the dashboard

**Essence load** has a row for each place the load can run out, after one with the last 5 minutes. Every panel says what
it shows when you hover its title. Fine is when the requests per second climb and the slowest 5 % stay where they were.
When they climb together, the rows below say what ran out:

| What you see | What it means | What to do |
|---|---|---|
| **The API's CPU** near 100 % | The api can't answer faster: requests wait for a CPU. | Make the endpoints the **by endpoint** panels name faster, or give it more or faster CPUs. |
| **Thread pool** waiting stays above a few | Something blocks the threads (starvation): requests wait though the CPU is free. | A fix in the code, not a bigger machine. |
| **Garbage collection** paused above a few %, or **Memory** that only climbs | Too much memory allocated, or kept (a leak). | A fix in the code; more memory only delays it. |
| **Database** connections waiting, or queries slower, while the api's CPU is low | PostgreSQL is the limit: its CPU or the NAS's disks. | Its container's CPU in **Apps**; a faster disk, or a dedicated server. |
| **Routing** or the **address search** slower while the api's CPU is low | OSRM or Photon is the limit: Best near you by road, trips and the search wait for them. | They share the NAS's CPUs and memory (each up to 5 GB): more of them, or a dedicated server. |
| **Turned away (429)** climbing | Many people behind one address (a mobile carrier's, a workplace's) share its rate limit: 120 requests a minute. | Raise `RateLimiting:PermitLimit` ([Configuration](configuration.md)). |
| **Connections waiting** above 0 | The api can't even accept the connections fast enough. | As for the CPU. |

**The machine itself.** The dashboard sees the api only. TrueNAS's **Reporting** shows the whole NAS (CPU, memory,
disks, network), and **Apps** each app's CPU and memory, Essence's postgres, routing and address search included, and the
NAS's other apps, which share it. Two signs that it's time for a machine of its own: the NAS's CPU or memory busy while
Essence is slow though none of its rows above is the limit, and the **network**'s outgoing traffic at your connection's
upload speed. Each new visitor of the web app downloads it once, about 4 MB, before their browser keeps it: a thousand new
visitors in an hour is 4 GB going out, about 9 Mbit/s: check that your upload speed isn't the limit. The map's
tiles come from OpenFreeMap, not from the NAS.
