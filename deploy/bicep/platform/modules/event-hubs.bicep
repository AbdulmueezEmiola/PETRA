// Standard is the cheapest tier with Kafka support (ADR 0002).
param location string
param instance string
param throughputUnits int
param publicNetworkAccess string

// Must match src/Petra.Contracts/Events/EventTypes.cs. Unlike the local broker,
// nothing here creates a missing topic on first use.
var topics = [
  'payment.received'
  'payment.cleared'
  'exception.raised'
  'exception.resolved'
  'payment.dlq'
]

resource namespace 'Microsoft.EventHub/namespaces@2024-01-01' = {
  name: 'evhns-petra-${instance}'
  location: location
  sku: {
    name: 'Standard'
    tier: 'Standard'
    capacity: throughputUnits
  }
  properties: {
    kafkaEnabled: true
    isAutoInflateEnabled: false
    minimumTlsVersion: '1.2'
    publicNetworkAccess: publicNetworkAccess
  }
}

// One at a time: parallel changes to one namespace can conflict.
@batchSize(1)
resource eventHubs 'Microsoft.EventHub/namespaces/eventhubs@2024-01-01' = [for topic in topics: {
  parent: namespace
  name: topic
  properties: {
    partitionCount: 2 // Messages are keyed by paymentId, so each payment stays in order.
    messageRetentionInDays: 7
  }
}]

// key-vault.bicep reads this rule's connection string straight into the vault.
resource appsRule 'Microsoft.EventHub/namespaces/authorizationRules@2024-01-01' = {
  parent: namespace
  name: 'petra-apps'
  properties: {
    rights: ['Send', 'Listen']
  }
  dependsOn: [eventHubs]
}

output namespaceName string = namespace.name
output kafkaBootstrapServers string = '${namespace.name}.servicebus.windows.net:9093'
