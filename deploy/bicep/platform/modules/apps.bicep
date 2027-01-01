// The eight PETRA apps. The setting names are the ones the code reads; the same
// images run in compose and kind with different values.
param location string
param environmentId string
param environmentDomain string
param imageRegistry string
param imageTag string

@secure()
param allowedIpRange string

param vaultUri string
param sqlServerFqdn string
param databaseName string
param cosmosEndpoint string
param blobServiceUri string
param kafkaBootstrapServers string

var internalDomain = 'internal.${environmentDomain}'

resource ingestionIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' existing = {
  name: 'id-petra-ingestion-api'
}
resource operationsIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' existing = {
  name: 'id-petra-operations-api'
}
resource processingIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' existing = {
  name: 'id-petra-processing-functions'
}
resource mcpIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' existing = {
  name: 'id-petra-mcp'
}

// Holds no credential: User Id only says which managed identity to use.
var sqlConnectionPrefix = 'Server=tcp:${sqlServerFqdn},1433;Database=${databaseName};Encrypt=True;Authentication=Active Directory Managed Identity;User Id='

var telemetryEnv = [
  { name: 'APPLICATIONINSIGHTS_CONNECTION_STRING', secretRef: 'appinsights-connection-string' }
]

// Processing.Functions is a generic host and reads DOTNET_ENVIRONMENT; the web
// apps read either.
var dotnetEnv = concat(telemetryEnv, [
  { name: 'DOTNET_ENVIRONMENT', value: 'Production' }
])

// Event Hubs' Kafka login: this literal user name, with the connection string
// as the password.
var kafkaEnv = [
  { name: 'Kafka__BootstrapServers', value: kafkaBootstrapServers }
  { name: 'Kafka__SecurityProtocol', value: 'SASL_SSL' }
  { name: 'Kafka__SaslMechanism', value: 'PLAIN' }
  { name: 'Kafka__SaslUsername', value: '$ConnectionString' }
  { name: 'Kafka__SaslPassword', secretRef: 'eventhubs-connection-string' }
]

var redisEnv = [
  { name: 'Redis__ConnectionString', secretRef: 'redis-connection-string' }
]

var cosmosEnv = [
  { name: 'Cosmos__Endpoint', value: cosmosEndpoint }
]

module ingestionApi 'app.bicep' = {
  params: {
    location: location
    environmentId: environmentId
    name: 'ingestion-api'
    image: '${imageRegistry}/ingestion-api:${imageTag}'
    identityName: ingestionIdentity.name
    targetPort: 5198
    vaultUri: vaultUri
    secretNames: ['appinsights-connection-string', 'eventhubs-connection-string']
    env: concat(dotnetEnv, kafkaEnv, [
      { name: 'ConnectionStrings__Petra', value: '${sqlConnectionPrefix}${ingestionIdentity.properties.clientId}' }
      { name: 'AZURE_CLIENT_ID', value: ingestionIdentity.properties.clientId }
      { name: 'BlobStorage__ServiceUri', value: blobServiceUri }
    ])
  }
}

module operationsApi 'app.bicep' = {
  params: {
    location: location
    environmentId: environmentId
    name: 'operations-api'
    image: '${imageRegistry}/operations-api:${imageTag}'
    identityName: operationsIdentity.name
    targetPort: 5219
    vaultUri: vaultUri
    secretNames: ['appinsights-connection-string', 'eventhubs-connection-string', 'redis-connection-string']
    env: concat(dotnetEnv, kafkaEnv, redisEnv, cosmosEnv, [
      { name: 'ConnectionStrings__Petra', value: '${sqlConnectionPrefix}${operationsIdentity.properties.clientId}' }
      { name: 'AZURE_CLIENT_ID', value: operationsIdentity.properties.clientId }
      // Trusts the caller's identity headers without checking them. Acceptable
      // only because web's IP rule is the sole way in.
      { name: 'Auth__Mode', value: 'DevHeader' }
    ])
  }
}

module processingFunctions 'app.bicep' = {
  params: {
    location: location
    environmentId: environmentId
    name: 'processing-functions'
    image: '${imageRegistry}/processing-functions:${imageTag}'
    identityName: processingIdentity.name
    ingress: 'none'
    cpu: '0.5'
    memory: '1Gi'
    vaultUri: vaultUri
    secretNames: ['appinsights-connection-string', 'eventhubs-connection-string', 'redis-connection-string']
    env: concat(dotnetEnv, kafkaEnv, redisEnv, cosmosEnv, [
      { name: 'ConnectionStrings__Petra', value: '${sqlConnectionPrefix}${processingIdentity.properties.clientId}' }
      { name: 'AZURE_CLIENT_ID', value: processingIdentity.properties.clientId }
      { name: 'CoreBanking__BaseUrl', value: 'https://corebanking-mock.${internalDomain}' }
    ])
  }
}

module mcp 'app.bicep' = {
  params: {
    location: location
    environmentId: environmentId
    name: 'mcp'
    image: '${imageRegistry}/mcp:${imageTag}'
    identityName: mcpIdentity.name
    targetPort: 5250
    vaultUri: vaultUri
    secretNames: ['appinsights-connection-string', 'redis-connection-string']
    env: concat(dotnetEnv, redisEnv, [
      { name: 'ConnectionStrings__Petra', value: '${sqlConnectionPrefix}${mcpIdentity.properties.clientId}' }
    ])
  }
}

module coreBankingMock 'app.bicep' = {
  params: {
    location: location
    environmentId: environmentId
    name: 'corebanking-mock'
    image: '${imageRegistry}/corebanking-mock:${imageTag}'
    identityName: 'id-petra-corebanking-mock'
    targetPort: 5134
    vaultUri: vaultUri
    secretNames: ['appinsights-connection-string']
    env: dotnetEnv
  }
}

module agent 'app.bicep' = {
  params: {
    location: location
    environmentId: environmentId
    name: 'agent'
    image: '${imageRegistry}/agent:${imageTag}'
    identityName: 'id-petra-agent'
    targetPort: 8000
    cpu: '0.5'
    memory: '1Gi'
    vaultUri: vaultUri
    secretNames: ['appinsights-connection-string', 'eventhubs-connection-string', 'redis-url', 'gemini-api-key']
    env: concat(telemetryEnv, [
      { name: 'PETRA_MODEL_PROVIDER', value: 'gemini' }
      { name: 'GEMINI_API_KEY', secretRef: 'gemini-api-key' }
      { name: 'REDIS_URL', secretRef: 'redis-url' }
      { name: 'MCP_SERVER_URL', value: 'https://mcp.${internalDomain}/mcp' }
      { name: 'COMPLIANCE_REVIEWER_URL', value: 'https://compliance-reviewer.${internalDomain}' }
      { name: 'KAFKA_BOOTSTRAP_SERVERS', value: kafkaBootstrapServers }
      { name: 'KAFKA_SECURITY_PROTOCOL', value: 'SASL_SSL' }
      { name: 'KAFKA_SASL_MECHANISM', value: 'PLAIN' }
      { name: 'KAFKA_SASL_USERNAME', value: '$ConnectionString' }
      { name: 'KAFKA_SASL_PASSWORD', secretRef: 'eventhubs-connection-string' }
    ])
  }
}

module complianceReviewer 'app.bicep' = {
  params: {
    location: location
    environmentId: environmentId
    name: 'compliance-reviewer'
    image: '${imageRegistry}/compliance-reviewer:${imageTag}'
    identityName: 'id-petra-compliance-reviewer'
    targetPort: 8100
    vaultUri: vaultUri
    secretNames: ['appinsights-connection-string', 'gemini-api-key']
    // Its model and endpoint already default to Gemini.
    env: concat(telemetryEnv, [
      { name: 'COMPLIANCE_REVIEWER_API_KEY', secretRef: 'gemini-api-key' }
    ])
  }
}

module web 'app.bicep' = {
  params: {
    location: location
    environmentId: environmentId
    name: 'web'
    image: '${imageRegistry}/web:${imageTag}'
    ingress: 'external'
    allowedIpRange: allowedIpRange
    targetPort: 8080
    // No trailing slash: nginx would then rewrite the path.
    env: [
      { name: 'INGESTION_API_UPSTREAM', value: 'https://ingestion-api.${internalDomain}' }
      { name: 'OPERATIONS_API_UPSTREAM', value: 'https://operations-api.${internalDomain}' }
      { name: 'ASSISTANT_UPSTREAM', value: 'https://agent.${internalDomain}' }
    ]
  }
  // nginx refuses to start if an upstream's name doesn't resolve.
  dependsOn: [ingestionApi, operationsApi, agent]
}
