// Standalone IaC for cosign image signing (see openspec/changes/close-ci-eval-gate-gaps).
// Deliberately independent of Sprint 6 Phase C's cutover, which doesn't exist yet.
targetScope = 'resourceGroup'

@description('Region to deploy into. Try fallbacks in order if this one lacks quota/capacity: northcentralus, denmarkeast, belgiumcentral, germanywestcentral.')
param location string = 'francecentral'

@description('Managed identity the Azure DevOps service connection federates to.')
param managedIdentityName string = 'id-image-signing'

@description('Name of the cosign signing key inside the vault.')
param keyName string = 'cosign-signing-key'

// Globally unique; derived from the resource group so repeat deploy/delete cycles during
// iteration don't collide with a soft-deleted vault from a prior attempt. Key Vault names
// are capped at 24 chars and uniqueString() always returns 13, so the prefix must stay <=11.
var keyVaultName = 'kv-sign-${uniqueString(resourceGroup().id)}'

// Built-in "Key Vault Crypto User" role - perform crypto ops (sign) with a key, not manage it.
var keyVaultCryptoUserRoleId = '12338af0-0e69-4776-bea7-57ae8d297424'

resource keyVault 'Microsoft.KeyVault/vaults@2023-07-01' = {
  name: keyVaultName
  location: location
  properties: {
    sku: {
      family: 'A'
      name: 'standard'
    }
    tenantId: subscription().tenantId
    enableRbacAuthorization: true
    enableSoftDelete: true
    // Not a free choice: this tenant enforces an Azure Policy baseline requiring purge
    // protection on every Key Vault (deploying with `false` is denied outright). Operational
    // consequence worth remembering - deleting this resource group soft-deletes the vault;
    // it then blocks reuse of the same name (derived deterministically below) for the
    // soft-delete retention window (default 90 days) until it's auto-purged.
    enablePurgeProtection: true
  }
}

resource signingKey 'Microsoft.KeyVault/vaults/keys@2023-07-01' = {
  parent: keyVault
  name: keyName
  properties: {
    kty: 'EC'
    curveName: 'P-256'
    keyOps: [
      'sign'
      'verify'
    ]
    rotationPolicy: {
      lifetimeActions: [
        {
          trigger: {
            // 28 days is Key Vault's minimum creation-based rotation interval.
            timeAfterCreate: 'P28D'
          }
          action: {
            type: 'rotate'
          }
        }
      ]
    }
  }
}

resource signingIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: managedIdentityName
  location: location
}

// Scoped to this one key, not the vault - the identity can sign with it and nothing else.
resource signingKeyCryptoUserAssignment 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(signingKey.id, signingIdentity.id, keyVaultCryptoUserRoleId)
  scope: signingKey
  properties: {
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', keyVaultCryptoUserRoleId)
    principalId: signingIdentity.properties.principalId
    principalType: 'ServicePrincipal'
  }
}

output keyVaultName string = keyVault.name
output keyVaultUri string = keyVault.properties.vaultUri
output keyName string = signingKey.name
output managedIdentityClientId string = signingIdentity.properties.clientId
output managedIdentityPrincipalId string = signingIdentity.properties.principalId
output managedIdentityResourceId string = signingIdentity.id
