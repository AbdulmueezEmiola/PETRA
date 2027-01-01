// One container app: a single replica, its own identity, and its secrets read
// from Key Vault by that identity.
param location string
param environmentId string
param name string
param image string

@description('Empty for an app that needs no Azure access.')
param identityName string = ''

param env array = []

@description('Vault secrets the app uses. Refer to them in env by the same name, with secretRef.')
param secretNames array = []
param vaultUri string = ''

@allowed(['none', 'internal', 'external'])
param ingress string = 'internal'

@description('Also the port of the /health probes. Ignored without ingress.')
param targetPort int = 0

@secure()
@description('Required for external ingress: the only range allowed in.')
param allowedIpRange string = ''

param cpu string = '0.25'
param memory string = '0.5Gi'

resource identity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' existing = if (!empty(identityName)) {
  name: identityName
}

var healthCheck = {
  path: '/health'
  port: targetPort
}

resource app 'Microsoft.App/containerApps@2025-01-01' = {
  name: name
  location: location
  identity: empty(identityName) ? {
    type: 'None'
  } : {
    type: 'UserAssigned'
    userAssignedIdentities: {
      '${identity.id}': {}
    }
  }
  properties: {
    environmentId: environmentId
    workloadProfileName: 'Consumption'
    configuration: {
      activeRevisionsMode: 'Single'
      secrets: [for secretName in secretNames: {
        name: secretName
        keyVaultUrl: '${vaultUri}secrets/${secretName}'
        identity: identity.id
      }]
      ingress: ingress == 'none' ? null : {
        external: ingress == 'external'
        targetPort: targetPort
        transport: 'http'
        allowInsecure: false
        // One Allow rule refuses every other address.
        ipSecurityRestrictions: ingress == 'external' ? [
          {
            name: 'approved-address'
            action: 'Allow'
            ipAddressRange: allowedIpRange
          }
        ] : null
      }
    }
    template: {
      containers: [
        {
          name: name
          image: image
          env: env
          resources: {
            cpu: json(cpu)
            memory: memory
          }
          // Without ingress there is no HTTP endpoint to check. A crash still
          // ends the process (ProcessExit.cs), and the platform restarts it.
          probes: ingress == 'none' ? [] : [
            {
              // Generous: the agent downloads its embedding model on first start.
              type: 'Startup'
              httpGet: healthCheck
              periodSeconds: 10
              failureThreshold: 30
            }
            {
              type: 'Readiness'
              httpGet: healthCheck
              periodSeconds: 10
              failureThreshold: 6
            }
            {
              type: 'Liveness'
              httpGet: healthCheck
              periodSeconds: 15
              failureThreshold: 6
            }
          ]
        }
      ]
      // Exactly one: the consumers and the core-banking mock's in-memory
      // idempotency store aren't built to run as several copies.
      scale: {
        minReplicas: 1
        maxReplicas: 1
      }
    }
  }
}
