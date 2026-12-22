# BTSPlatform deployment guide (local + Azure)

## 0. What gets deployed

Runtime components:

1. API (`BTSPlatform.API`, .NET 8). It also hosts the background simulation runner.
2. PostgreSQL 16 database.
3. Frontend (`bts-frontend`, React + Vite), optional.

Market data comes from Binance's public API (no API key needed).

The Azure template (`infra/main.bicep`) creates:

1. App Service Plan (Linux, B1) and App Service (API host).
2. PostgreSQL Flexible Server (Burstable B1ms) and the database.

## 1. Prerequisites

Local machine:

1. Docker Desktop.
2. .NET 8 SDK (only to run the API outside Docker).
3. Node.js 20+ and npm (only for the frontend).

Azure:

1. An Azure subscription and the Azure CLI (`az`).
2. Contributor permission on the target resource group.

## 2. Local: everything in Docker (recommended)

```bash
docker compose up --build
```

| Service | URL |
|---|---|
| API (Swagger) | `http://localhost:8080/swagger` |
| Health | `http://localhost:8080/api/v1/health` |
| PostgreSQL | `localhost:5432` (user `bts`, password `bts`; local only) |

In the `Development` environment the API applies the EF Core migrations on startup.

## 3. Local: API with the .NET SDK

Start only the database, then run the API:

```bash
docker compose up postgres -d
```

```powershell
$env:ASPNETCORE_ENVIRONMENT='Development'
$env:ConnectionStrings__Postgres='Host=localhost;Port=5432;Database=btsplatform;Username=bts;Password=bts'
dotnet run --project BTSPlatform.API
```

API: `http://localhost:5137/swagger`.

Frontend (proxies `/api` to `http://localhost:5137`, see `bts-frontend/vite.config.ts`):

```bash
cd bts-frontend
npm install
npm run dev          # http://localhost:3000
```

## 4. Azure

### 4.1 Login and resource group

```bash
az login
az account set --subscription "<SUBSCRIPTION_ID_OR_NAME>"
az group create --name rg-bts-dev --location westeurope
```

### 4.2 Deploy the infrastructure (Bicep)

The database password is read from an environment variable, so it never lives in the repository:

```powershell
$env:DB_ADMIN_PASSWORD='<STRONG_PASSWORD>'
```

```bash
az deployment group create \
  --resource-group rg-bts-dev \
  --template-file infra/main.bicep \
  --parameters infra/main.dev.bicepparam
```

### 4.3 Configure the App Service

Azure Portal → App Service → Configuration → Application settings:

| Setting | Value |
|---|---|
| `ConnectionStrings__Postgres` | `Host=<pg-host>;Port=5432;Database=btsplatform;Username=btsadmin;Password=<pw>;SSL Mode=Require` |
| `MIGRATE_ON_STARTUP` | `true` for the first start, then `false` |
| `EnableSwagger` | `false` (default) |
| `BacktestReadinessProfiles__ActiveProfile` | `Conservative` (default) or `Aggressive` |

The template already sets `ASPNETCORE_ENVIRONMENT=Production` and `ExternalProviders__MarketDataProvider=Binance`.
Prefer a Key Vault reference for the connection string over a plain value.

### 4.4 Publish the API

From CI (see `.github/workflows/deploy.yml`, optional `deploy_azure` input) or locally:

```bash
dotnet publish BTSPlatform.API/BTSPlatform.API.csproj -c Release -o publish
az webapp deploy --resource-group rg-bts-dev --name bts-dev-api --src-path publish --type zip
```

`az webapp deploy` with `--type zip` expects a zip archive: compress the `publish` folder first.

### 4.5 Frontend (optional)

Azure Static Web Apps (free tier):

1. App location `bts-frontend`.
2. Build command `npm run build`.
3. Output location `dist`.

The API has no CORS policy yet. Serve the frontend from the same domain as the API (reverse proxy), or add
CORS before exposing it on a different domain.

## 5. Validation checklist

1. `GET /api/v1/health` returns 200.
2. `POST /api/v1/simulations` with `{"symbol":"BTCUSDT","initialCapital":1000}` returns a running simulation.
3. `GET /api/v1/simulations/{id}/backtest-historical` returns results and the buy & hold comparison.
4. Swagger is only exposed where intended.

## 6. Troubleshooting

1. `Connection string is not configured`: `ConnectionStrings__Postgres` is missing.
2. Frontend cannot reach the API: check the proxy target in `bts-frontend/vite.config.ts`.
3. Backtest returns 400: the period exceeds the candle budget (25,000 candles including warm-up) or starts before 2017.
