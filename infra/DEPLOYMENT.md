# Azure Deployment Setup

## Prerequisites

- Azure CLI ≥ 2.60
- Azure subscription with Contributor access
- Azure Container Registry (ACR) created
- GitHub repository secrets configured

---

## 1. Create Azure Resources

```bash
# Login
az login
az account set --subscription "<YOUR_SUBSCRIPTION_ID>"

# Create resource group
az group create --name rg-bts-dev --location westeurope

# Create Azure Container Registry (Basic tier ~$5/month)
az acr create \
  --resource-group rg-bts-dev \
  --name btsacr \
  --sku Basic \
  --admin-enabled false

# Deploy all infrastructure via Bicep
az deployment group create \
  --resource-group rg-bts-dev \
  --template-file infra/main.bicep \
  --parameters infra/main.dev.bicepparam \
  --parameters dbAdminPassword="<STRONG_PASSWORD>"
```

---

## 2. Required GitHub Secrets

Set these in **Settings → Secrets and variables → Actions**:

| Secret | Description |
|--------|-------------|
| `AZURE_CREDENTIALS` | Service principal JSON (see below) |
| `AZURE_RESOURCE_GROUP` | e.g. `rg-bts-prod` |
| `ACR_LOGIN_SERVER` | e.g. `btsacr.azurecr.io` |
| `ACR_USERNAME` | ACR admin username or SP client ID |
| `ACR_PASSWORD` | ACR admin password or SP client secret |
| `DB_ADMIN_PASSWORD` | PostgreSQL admin password |
| `POSTGRES_CONNECTION_STRING` | Full connection string for App Service |

### Create Service Principal

```bash
az ad sp create-for-rbac \
  --name "bts-github-deploy" \
  --role Contributor \
  --scopes /subscriptions/<SUB_ID>/resourceGroups/rg-bts-prod \
  --sdk-auth
```
Paste the JSON output as the `AZURE_CREDENTIALS` secret.

---

## 3. Required App Service Environment Variables

Set in Azure Portal → App Service → Configuration → Application Settings:

| Variable | Value |
|----------|-------|
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `ConnectionStrings__Postgres` | `Host=<pg-host>;Port=5432;Database=btsplatform;Username=btsadmin;Password=<pw>;SSL Mode=Require` |
| `ExternalProviders__MarketDataProvider` | `CoinGecko` |
| `ML__ServiceUrl` | Internal URL of the Container App |
| `MIGRATE_ON_STARTUP` | `true` (first deploy only, then set to `false`) |
| `EnableSwagger` | `false` (set `true` for debugging only) |

---

## 4. Local Development

```bash
# Start full local stack
docker-compose up --build

# Services
# .NET API  → http://localhost:8080/swagger
# ML Service → http://localhost:8001/docs
# PostgreSQL → localhost:5432
```

---

## 5. Cost Estimates (West Europe, monthly)

| Resource | SKU | Estimate |
|----------|-----|----------|
| App Service Plan (B1) | Basic | ~$13 |
| PostgreSQL Flexible (B1ms) | Burstable | ~$14 |
| Container Apps (ML) | Consumption, scale-to-zero | ~$0–$3 |
| Container Registry (Basic) | Basic | ~$5 |
| Log Analytics | 5 GB free tier | ~$0 |
| **Total** | | **~$32–$35/month** |

---

## 6. Cost Optimisation Strategies

### Immediate Savings
- **Container Apps scale-to-zero**: ML service costs $0 when not receiving requests
- **No HA on PostgreSQL**: Save ~50% vs Standby mode; enable only for production
- **Geo-redundant backup disabled**: Reduce PostgreSQL storage costs
- **B1ms burstable**: CPU credits accumulate during idle, burst on demand
- **Basic ACR**: Only upgrade to Standard/Premium if geo-replication needed

### Further Reduction Options
- **Dev/staging environments**: Stop App Service outside business hours using Azure Automation
- **Shared App Service Plan**: Run multiple App Services on same B1 plan (up to resource limits)
- **PostgreSQL pause**: Burstable servers can be stopped (paused) to save ~100% compute when not in use
- **Dev environment PostgreSQL**: Use a single shared instance with separate schemas
- **Frontend**: Deploy to Azure Static Web Apps (Free tier, $0) instead of App Service

### Scaling Up (when needed)
- App Service: B1 → B2 → P1v3 (no code changes required)
- PostgreSQL: B1ms → B2ms → GP_Standard_D2s_v3 (online resize)
- Container Apps: Increase `maxReplicas` and resource allocation
