// Secrets for the two services the apps can't reach with a managed identity
// (Event Hubs over Kafka, and Redis), the Gemini key, and the Application
// Insights connection string. They are read here and never leave as outputs.
param location string
param instance string
param publicNetworkAccess string
param purgeProtection bool
param appInsightsName string
param eventHubsNamespaceName string
param redisName string

@secure()
param geminiApiKey string

var vaultReaderRoleId = '4633458b-17de-408a-b874-0445c86b69e6' // Key Vault Secrets User

// Which app reads which vault entry. An app can't read any other.
var grants = [
  { app: 'ingestion-api', entry: 'appinsights-connection-string' }
  { app: 'ingestion-api', entry: 'eventhubs-connection-string' }
  { app: 'operations-api', entry: 'appinsights-connection-string' }
  { app: 'operations-api', entry: 'eventhubs-connection-string' }
  { app: 'operations-api', entry: 'redis-connection-string' }
  { app: 'processing-functions', entry: 'appinsights-connection-string' }
  { app: 'processing-functions', entry: 'eventhubs-connection-string' }
  { app: 'processing-functions', entry: 'redis-connection-string' }
  { app: 'mcp', entry: 'appinsights-connection-string' }
  { app: 'mcp', entry: 'redis-connection-string' }
  { app: 'corebanking-mock', entry: 'appinsights-connection-string' }
  { app: 'agent', entry: 'appinsights-connection-string' }
  { app: 'agent', entry: 'eventhubs-connection-string' }
  { app: 'agent', entry: 'redis-url' }
  { app: 'agent', entry: 'gemini-api-key' }
  { app: 'compliance-reviewer', entry: 'appinsights-connection-string' }
  { app: 'compliance-reviewer', entry: 'gemini-api-key' }
]

resource appInsights 'Microsoft.Insights/components@2020-02-02' existing = {
  name: appInsightsName
}

resource eventHubsRule 'Microsoft.EventHub/namespaces/authorizationRules@2024-01-01' existing = {
  name: '${eventHubsNamespaceName}/petra-apps'
}

resource redis 'Microsoft.Cache/redisEnterprise@2025-07-01' existing = {
  name: redisName

  resource database 'databases' existing = {
    name: 'default'
  }
}

resource vault 'Microsoft.KeyVault/vaults@2023-07-01' = {
  name: 'kv-petra-${instance}'
  location: location
  properties: {
    sku: {
      family: 'A'
      name: 'standard'
    }
    tenantId: subscription().tenantId
    enableRbacAuthorization: true
    enableSoftDelete: true
    softDeleteRetentionInDays: 7 // The minimum: a deleted vault holds its name this long.
    // Left out rather than false, which Key Vault refuses.
    enablePurgeProtection: purgeProtection ? true : null
    publicNetworkAccess: publicNetworkAccess
  }
}

resource appInsightsSecret 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: vault
  name: 'appinsights-connection-string'
  properties: {
    value: appInsights.properties.ConnectionString
  }
}

resource eventHubsSecret 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: vault
  name: 'eventhubs-connection-string'
  properties: {
    value: eventHubsRule.listKeys().primaryConnectionString
  }
}

// The same Redis login in the two forms its clients expect: StackExchange.Redis
// for the .NET services, a URL for the Python agent.
resource redisConnectionStringSecret 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: vault
  name: 'redis-connection-string'
  properties: {
    value: '${redis.properties.hostName}:10000,password=${redis::database.listKeys().primaryKey},ssl=True,abortConnect=False'
  }
}

resource redisUrlSecret 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: vault
  name: 'redis-url'
  properties: {
    value: 'rediss://:${uriComponent(redis::database.listKeys().primaryKey)}@${redis.properties.hostName}:10000'
  }
}

resource geminiSecret 'Microsoft.KeyVault/vaults/secrets@2023-07-01' = {
  parent: vault
  name: 'gemini-api-key'
  properties: {
    value: geminiApiKey
  }
}

resource grantedIdentities 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' existing = [for grant in grants: {
  name: 'id-petra-${grant.app}'
}]

resource grantedSecrets 'Microsoft.KeyVault/vaults/secrets@2023-07-01' existing = [for grant in grants: {
  parent: vault
  name: grant.entry
}]

resource secretAccess 'Microsoft.Authorization/roleAssignments@2022-04-01' = [for (grant, i) in grants: {
  name: guid(vault.id, grant.entry, grant.app, vaultReaderRoleId)
  scope: grantedSecrets[i]
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', vaultReaderRoleId)
    principalId: grantedIdentities[i].properties.principalId
    principalType: 'ServicePrincipal'
  }
  dependsOn: [
    appInsightsSecret
    eventHubsSecret
    redisConnectionStringSecret
    redisUrlSecret
    geminiSecret
  ]
}]

output uri string = vault.properties.vaultUri
