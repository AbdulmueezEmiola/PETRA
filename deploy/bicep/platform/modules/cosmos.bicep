param location string
param instance string
param publicNetworkAccess string

resource account 'Microsoft.DocumentDB/databaseAccounts@2024-11-15' = {
  name: 'cosmos-petra-${instance}'
  location: location
  kind: 'GlobalDocumentDB'
  properties: {
    databaseAccountOfferType: 'Standard'
    locations: [
      {
        locationName: location
        failoverPriority: 0
      }
    ]
    capabilities: [
      {
        name: 'EnableServerless'
      }
    ]
    disableLocalAuth: true // No keys: identities only.
    minimalTlsVersion: 'Tls12'
    publicNetworkAccess: publicNetworkAccess
  }
}

resource database 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases@2024-11-15' = {
  parent: account
  name: 'petra'
  properties: {
    resource: {
      id: 'petra'
    }
  }
}

resource container 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases/containers@2024-11-15' = {
  parent: database
  name: 'audit'
  properties: {
    resource: {
      id: 'audit'
      partitionKey: {
        paths: ['/paymentId']
        kind: 'Hash'
      }
    }
  }
}

// Cosmos has its own data roles, separate from Azure's. Only two apps use the
// audit trail: one writes it, the other shows it.
var dataRoles = [
  {
    app: 'processing-functions'
    roleId: '00000000-0000-0000-0000-000000000002' // Data Contributor
  }
  {
    app: 'operations-api'
    roleId: '00000000-0000-0000-0000-000000000001' // Data Reader
  }
]

resource identities 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' existing = [for role in dataRoles: {
  name: 'id-petra-${role.app}'
}]

resource roleAssignments 'Microsoft.DocumentDB/databaseAccounts/sqlRoleAssignments@2024-11-15' = [for (role, i) in dataRoles: {
  parent: account
  name: guid(account.id, role.app, role.roleId)
  properties: {
    roleDefinitionId: '${account.id}/sqlRoleDefinitions/${role.roleId}'
    principalId: identities[i].properties.principalId
    scope: account.id
  }
}]

output endpoint string = account.properties.documentEndpoint
