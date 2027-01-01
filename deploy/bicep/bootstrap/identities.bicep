// The federated credentials are added by Azure DevOps when each service
// connection is created: their subject contains the connection's own ID, which
// doesn't exist before that. Neither identity ever has a client secret.
param location string

resource deployIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: 'id-petra-deploy'
  location: location
}

resource whatIfIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: 'id-petra-whatif'
  location: location
}

output deployPrincipalId string = deployIdentity.properties.principalId
output whatIfPrincipalId string = whatIfIdentity.properties.principalId
