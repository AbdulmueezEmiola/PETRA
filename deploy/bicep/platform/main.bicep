// The whole Azure platform: data services, messaging, monitoring and the apps.
// Everything here is disposable - deploy/scripts/teardown-azure.sh empties the
// resource group, and the next deployment rebuilds it under new names.
//
// Deployed in phases by pipelines/azure-pipelines.yml:
//   deployApps=false -> migration job -> deployApps=true -> smoke job
targetScope = 'resourceGroup'

@description('Region. If capacity is refused, delete any partial Container Apps environment, then try northcentralus, denmarkeast, belgiumcentral or germanywestcentral.')
param location string = 'francecentral'

@description('Suffix for globally unique names. Set by the bootstrap, changed by each teardown.')
@minLength(4)
@maxLength(8)
param instance string = resourceGroup().tags.instance

@description('The apps read their tables as soon as they start, so they are only deployed once the schema exists.')
param deployApps bool = false

@description('How the data services are reached. add-private-networking adds a private mode.')
@allowed(['public'])
param networkMode string = 'public'

@description('free: the serverless free offer. small: a fixed 10-DTU database, for subscriptions without that offer.')
@allowed(['free', 'small'])
param sqlSize string = 'free'

param redisSku string = 'Balanced_B0'

@minValue(1)
param eventHubsThroughputUnits int = 1

@description('Commit SHA of the images to run.')
param imageTag string

param imageRegistry string = 'ghcr.io/abdulmueezemiola'

@description('The only address or CIDR range that can open the web app.')
@secure()
@minLength(7)
param allowedIpRange string

@secure()
@minLength(1)
param geminiApiKey string

@description('Turn off if the subscription doesn\'t support budgets; the runbook has a manual cost check.')
param enableBudget bool = true

@secure()
param budgetEmail string = ''

@description('In the billing currency.')
param budgetAmount int = 100

@description('First day of a month. An existing budget keeps the date it was created with.')
param budgetStartDate string = utcNow('yyyy-MM-01')

@description('Can\'t be undone for a vault, and stops its name being freed early.')
param vaultPurgeProtection bool = false

var publicNetworkAccess = networkMode == 'public' ? 'Enabled' : 'Disabled'

module monitoring 'modules/monitoring.bicep' = {
  params: {
    location: location
    instance: instance
  }
}

module identities 'modules/identities.bicep' = {
  params: {
    location: location
  }
}

module sql 'modules/sql.bicep' = {
  params: {
    location: location
    instance: instance
    size: sqlSize
    publicNetworkAccess: publicNetworkAccess
  }
  dependsOn: [identities]
}

module cosmos 'modules/cosmos.bicep' = {
  params: {
    location: location
    instance: instance
    publicNetworkAccess: publicNetworkAccess
  }
  dependsOn: [identities]
}

module storage 'modules/storage.bicep' = {
  params: {
    location: location
    instance: instance
    publicNetworkAccess: publicNetworkAccess
  }
  dependsOn: [identities]
}

module eventHubs 'modules/event-hubs.bicep' = {
  params: {
    location: location
    instance: instance
    throughputUnits: eventHubsThroughputUnits
    publicNetworkAccess: publicNetworkAccess
  }
}

module redis 'modules/redis.bicep' = {
  params: {
    location: location
    instance: instance
    skuName: redisSku
    publicNetworkAccess: publicNetworkAccess
  }
}

module keyVault 'modules/key-vault.bicep' = {
  params: {
    location: location
    instance: instance
    publicNetworkAccess: publicNetworkAccess
    purgeProtection: vaultPurgeProtection
    appInsightsName: monitoring.outputs.appInsightsName
    eventHubsNamespaceName: eventHubs.outputs.namespaceName
    redisName: redis.outputs.name
    geminiApiKey: geminiApiKey
  }
  dependsOn: [identities]
}

module environment 'modules/environment.bicep' = {
  params: {
    location: location
    workspaceName: monitoring.outputs.workspaceName
  }
}

module migrateJob 'modules/migrate-job.bicep' = {
  params: {
    location: location
    environmentId: environment.outputs.id
    image: '${imageRegistry}/ingestion-api:migrate-${imageTag}'
    sqlServerFqdn: sql.outputs.serverFqdn
    databaseName: sql.outputs.databaseName
  }
  dependsOn: [identities]
}

module apps 'modules/apps.bicep' = if (deployApps) {
  params: {
    location: location
    environmentId: environment.outputs.id
    environmentDomain: environment.outputs.defaultDomain
    imageRegistry: imageRegistry
    imageTag: imageTag
    allowedIpRange: allowedIpRange
    vaultUri: keyVault.outputs.uri
    sqlServerFqdn: sql.outputs.serverFqdn
    databaseName: sql.outputs.databaseName
    cosmosEndpoint: cosmos.outputs.endpoint
    blobServiceUri: storage.outputs.blobServiceUri
    kafkaBootstrapServers: eventHubs.outputs.kafkaBootstrapServers
  }
}

module smokeJob 'modules/smoke-job.bicep' = if (deployApps) {
  params: {
    location: location
    environmentId: environment.outputs.id
    environmentDomain: environment.outputs.defaultDomain
    image: '${imageRegistry}/agent:${imageTag}'
  }
  dependsOn: [apps]
}

module budget 'modules/budget.bicep' = if (enableBudget) {
  params: {
    amount: budgetAmount
    startDate: budgetStartDate
    email: budgetEmail
  }
}

output webUrl string = 'https://web.${environment.outputs.defaultDomain}'
output workspaceName string = monitoring.outputs.workspaceName
