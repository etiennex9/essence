# Develop

[Essence](../README.md) › [Documentation](README.md)

Requires the .NET 11 SDK (Visual Studio 18.13 or later brings it).

```bash
dotnet build
dotnet test
```

`dotnet test` runs on Microsoft.Testing.Platform (opted in via `global.json`). Both leave out the Android app, which needs
the MAUI Android workload: [src/Essence.Mobile](../src/Essence.Mobile/README.md) says how to build it.
To add a migration after changing the model:

```bash
dotnet tool restore
dotnet ef migrations add <Name> --project src/Essence.Data --startup-project src/Essence.Data
```

To work on the map, run the back end in Docker and the web app with hot reload; it opens on <http://localhost:5173>,
an origin the API already allows:

```bash
docker compose up -d postgres migrate ingest api
```

```bash
dotnet watch --project src/Essence.Web
```

To check stations' hours at another time of day, add `?now=` and a moment with its offset to the page's address, e.g.
<http://localhost:5173/?now=2026-11-11T21:15:00-05:00>: the app's clock starts there and moves on with the real one. Only
a Debug build in the Development environment reads it (`src/Essence.Web/SimulatedTime.cs`); the prices' refreshes keep the
real clock. The API has its own: in the Development environment, `Clock__Now=2026-11-11T21:15:00-05:00` starts its clock
there, moving on with the real one, so `/stations/best` and `/trips/best` leave out the stations closed at that time of day
(`src/Essence.Api/SimulatedTime.cs`); elsewhere it's ignored. Give both the same moment to see the app and the API agree.

To run an app outside Docker, give it a connection string, e.g.
`ConnectionStrings__Essence="Host=localhost;Database=essence;Username=essence_writer;Password=…"`.
In the Development environment, logs are plain text and the ingest archive goes to `./data/archive`.
