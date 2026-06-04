# BTSPlatform deployment guide (local + Azure, step by step)

This guide is written for first-time users.

## 0. What will be deployed

Core runtime components:

1. API (`BTSPlatform.API`) on .NET 8.
2. PostgreSQL database.
3. Frontend (`bts-frontend`) for UI.
4. Optional ML service container.

Azure infra template (`infra/main.bicep`) creates:

1. Resource Group scoped resources.
2. App Service Plan + App Service (API host).
3. PostgreSQL Flexible Server + database.
4. Container Apps Environment + ML Container App.
5. Log Analytics workspace.

## 1. Prerequisites

Local machine:

1. Git
2. .NET 8 SDK
3. Docker Desktop
4. Node.js 20+ and npm (for frontend)

Azure:

1. Azure subscription
2. Azure CLI (`az`)
3. Permission to create resources (Contributor on target subscription/resource group)

## 2. Local deployment (minimal, recommended)

This is the easiest path and works with this repo only.

### 2.1 Start PostgreSQL in Docker

```bash
docker compose up postgres -d
```

### 2.2 Run API

PowerShell example:

```powershell
$env:ASPNETCORE_ENVIRONMENT='Development'
$env:ConnectionStrings__Postgres='Host=localhost;Port=5432;Database=btsplatform;Username=bts;Password=bts'
$env:ExternalProviders__MarketDataProvider='CoinGecko'
$env:BacktestReadinessProfiles__ActiveProfile='Aggressive'
dotnet run --project BTSPlatform.API
```

API should be available at:

1. `http://localhost:5137/swagger` (dotnet profile)
2. health: `http://localhost:5137/api/v1/health`

### 2.3 Run frontend

```bash
cd bts-frontend
npm install
npm run dev
```

Frontend default URL:

1. `http://localhost:3000`

Important:

1. Check `bts-frontend/vite.config.ts` proxy target and ensure it points to your API URL.

## 3. Local full stack with docker compose

`docker-compose.yml` references `../BTS-ML-Service`.

Use this only if you also have that folder available as sibling repo.

```bash
docker compose up --build
```

Expected services:

1. API: `http://localhost:8080/swagger`
2. PostgreSQL: `localhost:5432`
3. ML: `http://localhost:8001` (if ML repo exists)

## 4. Azure deployment from zero

This section assumes you start with an empty subscription.

### 4.0 Azure services you need to create

If you prefer Azure Portal over CLI, create these services in this order:

1. Resource Group (`rg-bts-dev`).
2. Azure Container Registry (Basic).
3. Deploy Bicep template (this creates App Service, PostgreSQL, Container Apps env/app, Log Analytics).
4. Static Web App (optional, for frontend hosting).

Portal navigation quick map:

1. Resource Group: Azure Portal -> Resource groups -> Create.
2. ACR: Azure Portal -> Container registries -> Create.
3. Bicep deployment: Azure Portal -> Resource group -> Deploy a custom template.
4. Static Web App: Azure Portal -> Static Web Apps -> Create.

### 4.1 Login and select subscription

```bash
az login
az account set --subscription "<SUBSCRIPTION_ID_OR_NAME>"
```

### 4.2 Create resource group

```bash
az group create --name rg-bts-dev --location westeurope
```

### 4.3 Create Azure Container Registry (ACR)

```bash
az acr create \
  --resource-group rg-bts-dev \
  --name <UNIQUE_ACR_NAME> \
  --sku Basic \
  --admin-enabled false
```

Get login server:

```bash
az acr show --name <UNIQUE_ACR_NAME> --query loginServer -o tsv
```

### 4.4 Deploy infrastructure (Bicep)

Set DB password first:

PowerShell:

```powershell
$env:DB_ADMIN_PASSWORD='<STRONG_PASSWORD>'
```

Deploy:

```bash
az deployment group create \
  --resource-group rg-bts-dev \
  --template-file infra/main.bicep \
  --parameters infra/main.dev.bicepparam \
  --parameters containerRegistryServer=<YOUR_ACR_LOGIN_SERVER> \
  --parameters dbAdminPassword=$DB_ADMIN_PASSWORD
```

### 4.5 Build and publish API

Option A (recommended now): deploy app code to App Service from CI/CD.

Option B: publish from local machine:

```bash
dotnet publish BTSPlatform.API/BTSPlatform.API.csproj -c Release
```

Then deploy to App Service using `az webapp deploy` or your CI pipeline.

### 4.6 Build and publish ML container image

If you have ML service source:

```bash
docker build -t <YOUR_ACR_LOGIN_SERVER>/bts-ml-prediction:latest <PATH_TO_ML_SERVICE>
az acr login --name <UNIQUE_ACR_NAME>
docker push <YOUR_ACR_LOGIN_SERVER>/bts-ml-prediction:latest
```

### 4.7 Configure App Service settings

Azure Portal -> App Service -> Configuration -> Application settings:

Required:

1. `ASPNETCORE_ENVIRONMENT=Production`
2. `ConnectionStrings__Postgres=Host=<pg-host>;Port=5432;Database=btsplatform;Username=btsadmin;Password=<pw>;SSL Mode=Require`
3. `ExternalProviders__MarketDataProvider=CoinGecko`
4. `ML__ServiceUrl=https://<container-app-fqdn>`
5. `MIGRATE_ON_STARTUP=true` (first start only)
6. `EnableSwagger=false`

Readiness profile selector:

1. `BacktestReadinessProfiles__ActiveProfile=Conservative` (recommended production default)

Optional fine-tuning:

1. `BacktestReadiness__ScoreReadyCandidate`
2. `BacktestReadiness__ScoreShadowOnly`
3. `BacktestReadiness__AccuracyGood`
4. `BacktestReadiness__DrawdownAcceptable`

After first successful startup:

1. Set `MIGRATE_ON_STARTUP=false`

### 4.8 Frontend deployment in Azure (recommended)

Recommended service:

1. Azure Static Web Apps (free tier available for early stage).

Basic steps:

1. Create Static Web App in Azure Portal.
2. Connect your GitHub repository.
3. Set app location to `bts-frontend`.
4. Build command: `npm run build`.
5. Output location: `dist`.

Important CORS note:

1. If frontend and API run on different domains, API must allow frontend origin via CORS policy.
2. Current API template does not include explicit CORS middleware yet.
3. If you deploy frontend separately, add CORS configuration in API before production traffic.

Alternative:

1. Keep frontend behind same domain/reverse proxy as API to avoid cross-origin issues.

## 5. Validation checklist after deploy

1. Health endpoint returns 200: `/api/v1/health`
2. Swagger available only where expected.
3. Can create simulation with `POST /api/v1/simulations`.
4. `signal-performance` returns non-error response.
5. `backtest-historical` returns `readiness` block.
6. Frontend can load dashboard and simulation pages.

## 6. How to switch Conservative vs Aggressive

Local:

1. Set `BacktestReadinessProfiles__ActiveProfile=Conservative` or `Aggressive` before starting API.

Azure:

1. Change App Setting `BacktestReadinessProfiles__ActiveProfile`.
2. Restart App Service.

## 7. Troubleshooting

Common issues:

1. `Connection string is not configured`: missing `ConnectionStrings__Postgres`.
2. Frontend cannot call API: Vite proxy target mismatch in `bts-frontend/vite.config.ts`.
3. CoinGecko rate/response issues: check `ExternalProviders` settings and logs.
4. No backtest evaluations (`evaluatedSignals=0`): widen date range or reduce lookahead.
5. Compose fails on ML: `../BTS-ML-Service` folder not present.

## 8. Optional CI/CD notes

Current workflow file:

1. `.github/workflows/deploy.yml`

It builds/tests and includes an optional Azure deploy job placeholder. You can extend that job with your chosen release strategy.
