// Parameter file for dev environment — safe defaults, no secrets
using 'main.bicep'

param env = 'dev'
param location = 'westeurope'
param containerRegistryServer = 'REPLACE_WITH_ACR_LOGIN_SERVER'
param mlImageTag = 'latest'
param dbAdminUser = 'btsadmin'
param dbAdminPassword = readEnvironmentVariable('DB_ADMIN_PASSWORD')
param dbName = 'btsplatform'
