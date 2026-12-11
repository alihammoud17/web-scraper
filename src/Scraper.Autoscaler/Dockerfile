# Build context is the repository root: docker build -f src/Scraper.Autoscaler/Dockerfile .
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first, from project files only, so this layer stays cached until a dependency changes.
COPY global.json Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/Scraper.Domain/Scraper.Domain.csproj src/Scraper.Domain/
COPY src/Scraper.Application/Scraper.Application.csproj src/Scraper.Application/
COPY src/Scraper.Infrastructure/Scraper.Infrastructure.csproj src/Scraper.Infrastructure/
COPY src/Scraper.Autoscaler/Scraper.Autoscaler.csproj src/Scraper.Autoscaler/
RUN dotnet restore src/Scraper.Autoscaler/Scraper.Autoscaler.csproj

COPY src/Scraper.Domain/ src/Scraper.Domain/
COPY src/Scraper.Application/ src/Scraper.Application/
COPY prompts/ prompts/
COPY src/Scraper.Infrastructure/ src/Scraper.Infrastructure/
COPY src/Scraper.Autoscaler/ src/Scraper.Autoscaler/
RUN dotnet publish src/Scraper.Autoscaler/Scraper.Autoscaler.csproj -c Release -o /app --no-restore

# The docker CLI and its compose plugin (static binaries) from the official image, pinned: the autoscaler runs
# "docker compose ... up --scale worker=N" over the mounted socket (ADR 0018).
FROM docker:29.5.2-cli AS docker-cli

FROM mcr.microsoft.com/dotnet/runtime:10.0
COPY --from=docker-cli /usr/local/bin/docker /usr/local/bin/docker
COPY --from=docker-cli /usr/local/libexec/docker/cli-plugins/docker-compose /usr/local/libexec/docker/cli-plugins/docker-compose
WORKDIR /app
COPY --from=build /app .
# Runs as root on purpose: the mounted /var/run/docker.sock is owned by root (its group differs between Docker Desktop and
# Linux hosts). Holding the socket is root-equivalent on the host anyway; ADR 0018 records this cost and its limits.
ENTRYPOINT ["dotnet", "Scraper.Autoscaler.dll"]
