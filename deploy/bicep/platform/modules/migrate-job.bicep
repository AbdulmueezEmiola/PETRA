// Applies the schema, then gives each app's identity its database access.
// Started by the pipeline between the infrastructure and the apps.
param location string
param environmentId string
param image string
param sqlServerFqdn string
param databaseName string

resource migrateIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' existing = {
  name: 'id-petra-migrate'
}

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

resource job 'Microsoft.App/jobs@2025-01-01' = {
  name: 'migrate'
  location: location
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: {
      '${migrateIdentity.id}': {}
    }
  }
  properties: {
    environmentId: environmentId
    workloadProfileName: 'Consumption'
    configuration: {
      triggerType: 'Manual'
      replicaTimeout: 1200
      replicaRetryLimit: 0 // The pipeline reports a failure; it's safe to start again.
      manualTriggerConfig: {
        parallelism: 1
        replicaCompletionCount: 1
      }
    }
    template: {
      containers: [
        {
          name: 'migrate'
          image: image
          env: [
            {
              name: 'ConnectionStrings__Petra'
              value: 'Server=tcp:${sqlServerFqdn},1433;Database=${databaseName};Encrypt=True;Connect Timeout=60;Authentication=Active Directory Managed Identity;User Id=${migrateIdentity.properties.clientId}'
            }
            {
              // <user name>=<client ID>:<access>, read by src/Petra.DbGrants.
              name: 'DB_GRANTS'
              value: join([
                '${ingestionIdentity.name}=${ingestionIdentity.properties.clientId}:readwrite'
                '${operationsIdentity.name}=${operationsIdentity.properties.clientId}:readwrite'
                '${processingIdentity.name}=${processingIdentity.properties.clientId}:readwrite'
                '${mcpIdentity.name}=${mcpIdentity.properties.clientId}:read'
              ], ';')
            }
          ]
          // Compiles the project before running, so it needs more than an app does.
          resources: {
            cpu: json('1.0')
            memory: '2Gi'
          }
        }
      ]
    }
  }
}
