// ─────────────────────────────────────────────────────────────────────────────
// BTS Platform — Azure Infrastructure
// Resources: App Service (B1) | PostgreSQL Flexible (Burstable B1ms) | Container Apps
// ─────────────────────────────────────────────────────────────────────────────

@description('Short environment name prefix used for all resource names')
@allowed(['dev', 'stg', 'prod'])
param env string = 'dev'

@description('Azure region for all resources')
param location string = resourceGroup().location

@description('Container registry login server (e.g. myacr.azurecr.io)')
param containerRegistryServer string

@description('ML service container image tag')
param mlImageTag string = 'latest'

@description('PostgreSQL admin username')
param dbAdminUser string = 'btsadmin'

@description('PostgreSQL admin password — inject via CI secret, never hardcode')
@secure()
param dbAdminPassword string

@description('Initial database name')
param dbName string = 'btsplatform'

// ─── Naming ──────────────────────────────────────────────────────────────────
var prefix   = 'bts-${env}'
var appName  = '${prefix}-api'
var planName = '${prefix}-plan'
var pgName   = '${prefix}-pg'
var caEnvName = '${prefix}-cae'
var caAppName = '${prefix}-ml'
var logName  = '${prefix}-logs'
var acrPullId = '7f951cdd-cf9e-4d44-9d0c-fef900a12c53' // AcrPull built-in role

// ─── Log Analytics (free 5 GB/month) ─────────────────────────────────────────
resource logWorkspace 'Microsoft.OperationalInsights/workspaces@2023-09-01' = {
  name: logName
  location: location
  properties: {
    sku: { name: 'PerGB2018' }
    retentionInDays: 30           // minimum — reduces cost
    features: { enableLogAccessUsingOnlyResourcePermissions: true }
  }
}

// ─── App Service Plan — Basic B1 (~$13/month) ────────────────────────────────
resource appServicePlan 'Microsoft.Web/serverfarms@2023-12-01' = {
  name: planName
  location: location
  sku: {
    name: 'B1'
    tier: 'Basic'
    size: 'B1'
    capacity: 1
  }
  kind: 'linux'
  properties: {
    reserved: true   // required for Linux
  }
}

// ─── App Service — .NET 8 backend ────────────────────────────────────────────
resource appService 'Microsoft.Web/sites@2023-12-01' = {
  name: appName
  location: location
  kind: 'app,linux'
  identity: {
    type: 'SystemAssigned'
  }
  properties: {
    serverFarmId: appServicePlan.id
    httpsOnly: true
    siteConfig: {
      linuxFxVersion: 'DOTNETCORE|8.0'
      http20Enabled: true
      minTlsVersion: '1.2'
      ftpsState: 'Disabled'
      alwaysOn: false            // disabled on Basic — saves cost; enable if needed
      healthCheckPath: '/api/v1/health'
      appSettings: [
        { name: 'ASPNETCORE_ENVIRONMENT',               value: 'Production' }
        { name: 'ASPNETCORE_URLS',                      value: 'http://+:8080' }
        { name: 'WEBSITES_PORT',                        value: '8080' }
        // Connection string injected at deploy time via CI or Key Vault reference
        { name: 'ConnectionStrings__Postgres',          value: '' }
        { name: 'ExternalProviders__MarketDataProvider', value: 'CoinGecko' }
        { name: 'ML__ServiceUrl',                       value: 'https://${caAppName}.${caEnv.properties.defaultDomain}' }
        { name: 'APPLICATIONINSIGHTS_CONNECTION_STRING', value: '' }
      ]
    }
  }
}

// ─── PostgreSQL Flexible Server — Burstable B1ms (~$12–15/month) ─────────────
resource postgresServer 'Microsoft.DBforPostgreSQL/flexibleServers@2023-12-01-preview' = {
  name: pgName
  location: location
  sku: {
    name: 'Standard_B1ms'       // 1 vCore, 2 GB RAM — lowest burstable
    tier: 'Burstable'
  }
  properties: {
    administratorLogin: dbAdminUser
    administratorLoginPassword: dbAdminPassword
    version: '16'
    storage: {
      storageSizeGB: 32          // minimum allowed
      autoGrow: 'Disabled'       // avoids unexpected cost growth
    }
    backup: {
      backupRetentionDays: 7
      geoRedundantBackup: 'Disabled'  // disabled — saves ~50% on backup cost
    }
    highAvailability: {
      mode: 'Disabled'           // no HA for dev/low cost — enable for prod
    }
    authConfig: {
      activeDirectoryAuth: 'Disabled'
      passwordAuth: 'Enabled'
    }
  }
}

resource postgresDb 'Microsoft.DBforPostgreSQL/flexibleServers/databases@2023-12-01-preview' = {
  parent: postgresServer
  name: dbName
  properties: {
    charset: 'UTF8'
    collation: 'en_US.utf8'
  }
}

// Allow App Service outbound IPs (firewall rule — adjust for VNet integration)
resource postgresFirewallAppService 'Microsoft.DBforPostgreSQL/flexibleServers/firewallRules@2023-12-01-preview' = {
  parent: postgresServer
  name: 'allow-app-service'
  properties: {
    startIpAddress: '0.0.0.0'   // Azure services — refine with actual IPs or VNet
    endIpAddress: '0.0.0.0'
  }
}

// ─── Container Apps Environment ───────────────────────────────────────────────
resource caEnv 'Microsoft.App/managedEnvironments@2024-03-01' = {
  name: caEnvName
  location: location
  properties: {
    appLogsConfiguration: {
      destination: 'log-analytics'
      logAnalyticsConfiguration: {
        customerId: logWorkspace.properties.customerId
        sharedKey: logWorkspace.listKeys().primarySharedKey
      }
    }
  }
}

// ─── ML Prediction — Container App (scale-to-zero = free when idle) ──────────
resource mlContainerApp 'Microsoft.App/containerApps@2024-03-01' = {
  name: caAppName
  location: location
  identity: {
    type: 'SystemAssigned'
  }
  properties: {
    managedEnvironmentId: caEnv.id
    configuration: {
      ingress: {
        external: false           // internal only — called by App Service
        targetPort: 8000
        transport: 'auto'
      }
      registries: [
        {
          server: containerRegistryServer
          identity: 'system'     // uses managed identity for ACR pull
        }
      ]
    }
    template: {
      containers: [
        {
          name: 'ml-prediction'
          image: '${containerRegistryServer}/bts-ml-prediction:${mlImageTag}'
          resources: {
            cpu: json('0.25')    // 0.25 vCPU — lowest possible
            memory: '0.5Gi'      // 512 MB
          }
          env: [
            { name: 'USE_STUB',     value: 'true' }
            { name: 'MODEL_PATH',   value: '/app/models/model.pkl' }
            { name: 'PORT',         value: '8000' }
          ]
          probes: [
            {
              type: 'Readiness'
              httpGet: { path: '/health', port: 8000, scheme: 'HTTP' }
              initialDelaySeconds: 10
              periodSeconds: 20
            }
            {
              type: 'Liveness'
              httpGet: { path: '/health', port: 8000, scheme: 'HTTP' }
              initialDelaySeconds: 15
              periodSeconds: 30
            }
          ]
        }
      ]
      scale: {
        minReplicas: 0           // scale-to-zero = $0 when not used
        maxReplicas: 2
        rules: [
          {
            name: 'http-scaling'
            http: { metadata: { concurrentRequests: '10' } }
          }
        ]
      }
    }
  }
}

// ─── Outputs ─────────────────────────────────────────────────────────────────
output appServiceUrl       string = 'https://${appService.properties.defaultHostName}'
output postgresHost        string = postgresServer.properties.fullyQualifiedDomainName
output mlContainerAppUrl   string = 'https://${mlContainerApp.properties.configuration.ingress.fqdn}'
output appServicePrincipalId string = appService.identity.principalId
