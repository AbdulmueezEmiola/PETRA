param location string
param instance string
param size string
param publicNetworkAccess string

// Creates the schema and every other identity's database user
// (src/Petra.DbGrants), so it has to be the server's administrator.
resource migrateIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' existing = {
  name: 'id-petra-migrate'
}

var sizes = {
  // Never pauses while the apps run, because the outbox publishers poll every
  // second. Once the free allowance is used it bills instead of stopping mid-demo.
  free: {
    sku: {
      name: 'GP_S_Gen5'
      tier: 'GeneralPurpose'
      family: 'Gen5'
      capacity: 1
    }
    properties: {
      minCapacity: json('0.5')
      autoPauseDelay: 60
      useFreeLimit: true
      freeLimitExhaustionBehavior: 'BillOverUsage'
      maxSizeBytes: 34359738368
      requestedBackupStorageRedundancy: 'Local'
    }
  }
  small: {
    sku: {
      name: 'S0'
      tier: 'Standard'
    }
    properties: {
      requestedBackupStorageRedundancy: 'Local'
    }
  }
}

resource server 'Microsoft.Sql/servers@2023-08-01' = {
  name: 'sql-petra-${instance}'
  location: location
  properties: {
    minimalTlsVersion: '1.2'
    publicNetworkAccess: publicNetworkAccess
    administrators: {
      administratorType: 'ActiveDirectory'
      principalType: 'Application'
      login: migrateIdentity.name
      // For a managed identity this is the client ID, not the principal ID.
      sid: migrateIdentity.properties.clientId
      tenantId: subscription().tenantId
      azureADOnlyAuthentication: true // No password logins at all.
    }
  }
}

resource database 'Microsoft.Sql/servers/databases@2023-08-01' = {
  parent: server
  name: 'Petra'
  location: location
  sku: sizes[size].sku
  properties: sizes[size].properties
}

// Container Apps has no fixed outbound address here. 0.0.0.0 admits any Azure
// address, so the Entra login is what protects the database.
resource allowAzure 'Microsoft.Sql/servers/firewallRules@2023-08-01' = if (publicNetworkAccess == 'Enabled') {
  parent: server
  name: 'AllowAllWindowsAzureIps'
  properties: {
    startIpAddress: '0.0.0.0'
    endIpAddress: '0.0.0.0'
  }
}

// The data migration opens this rule for one laptop. Declaring it here means
// the next deployment closes it again: it becomes a copy of the rule above.
resource temporaryAdmin 'Microsoft.Sql/servers/firewallRules@2023-08-01' = if (publicNetworkAccess == 'Enabled') {
  parent: server
  name: 'temporary-admin'
  properties: {
    startIpAddress: '0.0.0.0'
    endIpAddress: '0.0.0.0'
  }
}

output serverFqdn string = server.properties.fullyQualifiedDomainName
output databaseName string = database.name
