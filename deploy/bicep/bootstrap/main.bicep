// One-time setup, run by the subscription owner before the pipeline can deploy
// anything: the two resource groups and the pipeline's own identities.
// See docs/runbooks/migration-to-azure.md, "First-time setup".
targetScope = 'subscription'

@description('Region for the resource groups and identities. The platform itself can use another one.')
param location string = 'francecentral'

@description('Suffix for the platform\'s globally unique names. On a re-run, pass the platform group\'s current tag: a new value would make the next deployment create a second set of resources.')
@minLength(4)
@maxLength(8)
param instance string

resource deployGroup 'Microsoft.Resources/resourceGroups@2024-03-01' = {
  name: 'rg-petra-deploy'
  location: location
}

resource platformGroup 'Microsoft.Resources/resourceGroups@2024-03-01' = {
  name: 'rg-petra-platform'
  location: location
  tags: {
    instance: instance
  }
}

// Outside the platform group, so emptying that group can't remove them.
module identities 'identities.bicep' = {
  scope: deployGroup
  params: {
    location: location
  }
}

module access 'platform-access.bicep' = {
  scope: platformGroup
  params: {
    deployPrincipalId: identities.outputs.deployPrincipalId
    whatIfPrincipalId: identities.outputs.whatIfPrincipalId
  }
}
