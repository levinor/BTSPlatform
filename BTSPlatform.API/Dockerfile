# ── Build stage ──────────────────────────────────────────────────────────────
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY ["BTSPlatform.API/BTSPlatform.API.csproj",                 "BTSPlatform.API/"]
COPY ["BTSPlatform.Application/BTSPlatform.Application.csproj", "BTSPlatform.Application/"]
COPY ["BTSPlatform.Domain/BTSPlatform.Domain.csproj",           "BTSPlatform.Domain/"]
COPY ["BTSPlatform.Infrastructure/BTSPlatform.Infrastructure.csproj", "BTSPlatform.Infrastructure/"]

RUN dotnet restore "BTSPlatform.API/BTSPlatform.API.csproj" --locked-mode

COPY . .
RUN dotnet publish "BTSPlatform.API/BTSPlatform.API.csproj" \
    -c Release \
    -o /app/publish \
    /p:UseAppHost=false \
    /p:PublishTrimmed=false

# ── Runtime stage ─────────────────────────────────────────────────────────────
FROM mcr.microsoft.com/dotnet/aspnet:8.0-alpine AS final

# Run as non-root for security
RUN addgroup -S appgroup && adduser -S appuser -G appgroup
WORKDIR /app

EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Production
ENV DOTNET_RUNNING_IN_CONTAINER=true

COPY --from=build --chown=appuser:appgroup /app/publish .

HEALTHCHECK --interval=30s --timeout=10s --start-period=15s --retries=3 \
    CMD wget -qO- http://localhost:8080/api/v1/health || exit 1

USER appuser
ENTRYPOINT ["dotnet", "BTSPlatform.API.dll"]