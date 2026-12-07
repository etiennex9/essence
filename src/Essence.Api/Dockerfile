# Build context: the repository root (see docker-compose.yml).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props Directory.Packages.props global.json .editorconfig ./
COPY src/Essence.Contracts/Essence.Contracts.csproj src/Essence.Contracts/
COPY src/Essence.Data/Essence.Data.csproj src/Essence.Data/
COPY src/Essence.Hours/Essence.Hours.csproj src/Essence.Hours/
COPY src/Essence.Ranking/Essence.Ranking.csproj src/Essence.Ranking/
COPY src/Essence.Api/Essence.Api.csproj src/Essence.Api/
RUN dotnet restore src/Essence.Api/Essence.Api.csproj
COPY src/Essence.Contracts/ src/Essence.Contracts/
COPY src/Essence.Data/ src/Essence.Data/
COPY src/Essence.Hours/ src/Essence.Hours/
COPY src/Essence.Ranking/ src/Essence.Ranking/
COPY src/Essence.Api/ src/Essence.Api/
RUN dotnet publish src/Essence.Api/Essence.Api.csproj --configuration Release --no-restore --output /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
# The GitHub repository (owner/name) the image is built from, which publish.yml passes: /app-updates/android offers its
# Android app's releases (AndroidReleases.cs). Empty in a local build, where that's off; AndroidUpdates__Repository overrides it.
ARG ESSENCE_REPOSITORY=
ENV AndroidUpdates__Repository=${ESSENCE_REPOSITORY}
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
# The API on 8080, and its metrics on 9464 (Metrics:Port, docs/monitoring.md): /metrics and /health/load, which the web
# container doesn't forward.
ENV ASPNETCORE_HTTP_PORTS=8080;9464
EXPOSE 8080 9464
ENTRYPOINT ["dotnet", "Essence.Api.dll"]
