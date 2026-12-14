# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY apps/api/ProcessLens.Api.csproj apps/api/
RUN dotnet restore apps/api/ProcessLens.Api.csproj

COPY apps/api/ apps/api/
RUN dotnet publish apps/api/ProcessLens.Api.csproj \
      --configuration Release \
      --no-restore \
      --output /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app

# curl is used only by the Compose healthcheck against GET /health.
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish ./

ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    PROCESSLENS_DATA_MODE=Synthetic \
    PROCESSLENS_SYNTHETIC_DATA=true

LABEL org.opencontainers.image.title="ProcessLens API" \
      org.opencontainers.image.description="Synthetic equipment-data and SPC API; contains no real factory data" \
      com.processlens.data-mode="synthetic"

EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "ProcessLens.Api.dll"]
