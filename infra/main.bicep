// ─────────────────────────────────────────────────────────────────────────────
// BTS Platform — Azure Infrastructure
// Resources: App Service (B1) | PostgreSQL Flexible (Burstable B1ms)
// ─────────────────────────────────────────────────────────────────────────────

@description('Short environment name prefix used for all resource names')
@allowed(['dev', 'stg', 'prod'])
param env string = 'dev'

@description('Azure region for all resources')
param location string = resourceGroup().location

@description('PostgreSQL admin username')
param dbAdminUser string = 'btsadmin'

@description('PostgreSQL admin password — inject via CI secret, never hardcode')
@secure()
param dbAdminPassword string

@description('Initial database name')
param dbName string = 'btsplatform'

@description('Apply EF Core migrations when the API starts. Enable for the first deployment and for schema upgrades (back up the database first: some migrations are destructive).')
param migrateOnStartup bool = false

@description('Suffix that makes the globally unique names (App Service, PostgreSQL) unique. Defaults to a hash of the resource group.')
@minLength(4)
@maxLength(13)
param nameSuffix string = take(uniqueString(resourceGroup().id), 6)

// ─── Naming ──────────────────────────────────────────────────────────────────
var prefix   = 'bts-${env}'
var appName  = '${prefix}-api-${nameSuffix}'   // globally unique (*.azurewebsites.net)
var planName = '${prefix}-plan'
var pgName   = '${prefix}-pg-${nameSuffix}'    // globally unique (*.postgres.database.azure.com)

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
      // ARM replaces the whole list on every deployment: every setting the API needs lives here,
      // so a redeploy never leaves the app without its database. Settings added by hand in the
      // portal are overwritten. For production, move the connection string to a Key Vault reference.
      appSettings: [
        { name: 'ASPNETCORE_ENVIRONMENT',               value: 'Production' }
        { name: 'ASPNETCORE_URLS',                      value: 'http://+:8080' }
        { name: 'WEBSITES_PORT',                        value: '8080' }
        { name: 'ConnectionStrings__Postgres',          value: 'Host=${postgresServer.properties.fullyQualifiedDomainName};Port=5432;Database=${dbName};Username=${dbAdminUser};Password=${dbAdminPassword};SSL Mode=Require' }
        { name: 'MIGRATE_ON_STARTUP',                   value: string(migrateOnStartup) }
        { name: 'ExternalProviders__MarketDataProvider', value: 'Binance' }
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

// ─── Outputs ─────────────────────────────────────────────────────────────────
output appServiceName      string = appService.name
output appServiceUrl       string = 'https://${appService.properties.defaultHostName}'
output postgresHost        string = postgresServer.properties.fullyQualifiedDomainName
output appServicePrincipalId string = appService.identity.principalId
