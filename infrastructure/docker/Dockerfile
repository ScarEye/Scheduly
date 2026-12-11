FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props Directory.Packages.props global.json ./
COPY src ./src
ARG PROJECT
RUN set -eu; \
    name=$(basename "$PROJECT" .csproj); \
    dotnet publish "$PROJECT" -c Release -o /app; \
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
