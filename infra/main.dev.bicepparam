// Parameter file for dev environment — safe defaults, no secrets
using 'main.bicep'

param env = 'dev'
param location = 'westeurope'
param dbAdminUser = 'btsadmin'
param dbAdminPassword = readEnvironmentVariable('DB_ADMIN_PASSWORD')
param dbName = 'btsplatform'
