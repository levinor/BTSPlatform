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
3. Node.js 20.19+ or 22.12+ and npm (only for the frontend; required by Vite 8).

Azure:

1. An Azure subscription and the Azure CLI (`az`).
2. Contributor permission on the target resource group.

## 2. Local: everything in Docker (recommended)

```bash
docker compose up --build
```

| Service | URL |
|---|---|
| API (Swagger) | `http://localhost:8080/swagger` (bound to `127.0.0.1` only) |
| Health | `http://localhost:8080/api/v1/health` |
| PostgreSQL | `localhost:5432` (user `bts`, password `bts`; local only) |

In the `Development` environment the API applies the EF Core migrations on startup. **Back up an existing
database first:** the Phase 1.A migration deletes all existing simulations and their history.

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

> **Security first.** The API has **no authentication**: anyone who can reach it can create, pause and close
> simulations. Disabling Swagger is not access control. Before the App Service is reachable from the internet,
> enable **App Service Authentication** (Microsoft Entra ID) or restrict access (access restrictions by IP, or a
> private endpoint). Treat this deployment as a private demo.

> **Back up before upgrading.** With `migrateOnStartup=true` the API applies pending migrations on start, and
> the Phase 1.A migration deletes all existing simulations and their history. Take a backup of an existing
> database (`pg_dump`, or a PostgreSQL Flexible Server backup) first. A fresh database is not affected.

All commands below are PowerShell, so the password variable and the deployment run in the same shell.

### 4.1 Login and resource group

```powershell
az login
az account set --subscription "<SUBSCRIPTION_ID_OR_NAME>"
az group create --name rg-bts-dev --location westeurope
```

### 4.2 Deploy the infrastructure (Bicep)

The App Service and PostgreSQL names must be unique across all of Azure. The template appends a suffix derived
from the resource group (`nameSuffix`, e.g. `bts-dev-api-3fk2qa`); pass your own with
`--parameters nameSuffix=<4-13 lowercase letters/digits>` if you prefer.

The database password is read from an environment variable, so it never lives in the repository. The
`.bicepparam` file already points at `main.bicep`:

```powershell
$env:DB_ADMIN_PASSWORD = '<STRONG_PASSWORD>'

# First deployment: create the schema on startup.
az deployment group create `
  --name bts-infra `
  --resource-group rg-bts-dev `
  --parameters infra/main.dev.bicepparam `
  --parameters migrateOnStartup=true `
  --query properties.outputs

# Keep the App Service name for the publish step.
$appName = az deployment group show --resource-group rg-bts-dev --name bts-infra `
  --query properties.outputs.appServiceName.value -o tsv
```

### 4.3 App settings

The template writes **all** application settings: `ASPNETCORE_ENVIRONMENT=Production`, the PostgreSQL
connection string (built from the server it creates and the password above), `MIGRATE_ON_STARTUP` and
`ExternalProviders__MarketDataProvider=Binance`.

ARM replaces the whole list on every deployment, so settings added by hand in the portal are lost on the next
redeploy. Add any other setting (`EnableSwagger`, `BacktestReadinessProfiles__ActiveProfile`, …) to
`appSettings` in `main.bicep`. For production, move the connection string to a Key Vault reference.

After the first successful start, redeploy without `migrateOnStartup=true` (it defaults to `false`).

### 4.4 Publish the API

`az webapp deploy --type zip` needs a ZIP file with the published files at its root:

```powershell
dotnet publish BTSPlatform.API/BTSPlatform.API.csproj -c Release -o publish
Compress-Archive -Path publish/* -DestinationPath api.zip -Force
az webapp deploy --resource-group rg-bts-dev --name $appName --src-path api.zip --type zip
```

The `optional-deploy-azure` job in `.github/workflows/deploy.yml` is a **placeholder**: it logs in and prints
instructions, but it does not deploy. A green run of it is not a release.

### 4.5 Frontend (optional)

The frontend calls the API with the relative base `/api/v1` (`bts-frontend/src/api/client.ts`), so it only
works when the browser can reach `/api` **on the same origin** that serves the page:

- **Same origin (works today):** serve `bts-frontend/dist` from the same host as the API, or put both behind
  one reverse proxy that routes `/api/*` to the App Service.
- **Separate origins (e.g. Static Web Apps + App Service):** requires two changes that do not exist yet: a
  configurable API base URL in the frontend build, and a CORS policy in the API for the frontend's origin.

## 5. Validation checklist

1. `GET /api/v1/health` returns 200.
2. Unauthenticated requests are rejected (if you enabled App Service Authentication).
3. `POST /api/v1/simulations` with `{"symbol":"BTCUSDT","initialCapital":1000}` returns a running simulation.
4. `GET /api/v1/simulations/{id}/backtest-historical` returns results and the buy & hold comparison.

## 6. Troubleshooting

1. `Connection string is not configured`: `ConnectionStrings__Postgres` is missing; redeploy the template.
2. A setting changed in the portal disappeared: the template overwrote it; add it to `main.bicep`.
3. Frontend cannot reach the API: check the proxy target in `bts-frontend/vite.config.ts` (local) or the same-origin routing (Azure).
4. Backtest returns 400: the period exceeds the candle budget (25,000 candles including warm-up) or starts before 2017.
