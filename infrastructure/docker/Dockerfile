# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props Directory.Packages.props global.json ./
COPY src ./src
ARG PROJECT
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1 \
    NUGET_XMLDOC_MODE=skip \
    NUGET_CERT_REVOCATION_MODE=offline
RUN --mount=type=cache,id=scheduly-nuget,target=/root/.nuget/packages \
    set -eu; \
    name=$(basename "$PROJECT" .csproj); \
    published=0; \
    for i in 1 2 3; do \
      if dotnet publish "$PROJECT" -c Release -o /app; then published=1; break; fi; \
      echo "publish failed ($i/3), retrying"; \
      sleep 8; \
    done; \
    [ "$published" = 1 ]; \
    printf '#!/bin/sh\nexec dotnet %s.dll "$@"\n' "$name" > /app/entrypoint.sh; \
    chmod +x /app/entrypoint.sh

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
USER root
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*
COPY --from=build /app .
RUN chmod +x /app/entrypoint.sh
USER $APP_UID
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["/app/entrypoint.sh"]
