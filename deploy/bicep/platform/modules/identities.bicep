// One identity per app, so each can be given only the access it needs. web has
// none: it only forwards requests. Other modules look these up by name.
param location string

var names = [
  'ingestion-api'
  'operations-api'
  'processing-functions'
  'mcp'
  'corebanking-mock'
  'agent'
  'compliance-reviewer'
  'migrate'
]

resource identities 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = [for name in names: {
  name: 'id-petra-${name}'
  location: location
}]
