// Runs the full payment flow from inside the environment, because the
// pipeline's agents are outside web's IP rule.
param location string
param environmentId string
param environmentDomain string

@description('Only used for its Python; the script needs nothing beyond the standard library.')
param image string

var internalDomain = 'internal.${environmentDomain}'

resource job 'Microsoft.App/jobs@2025-01-01' = {
  name: 'smoke'
  location: location
  properties: {
    environmentId: environmentId
    workloadProfileName: 'Consumption'
    configuration: {
      triggerType: 'Manual'
      replicaTimeout: 1800
      replicaRetryLimit: 0
      manualTriggerConfig: {
        parallelism: 1
        replicaCompletionCount: 1
      }
    }
    template: {
      containers: [
        {
          name: 'smoke'
          image: image
          command: ['python', '-c', loadTextContent('../../../scripts/smoke_check.py')]
          env: [
            { name: 'INGESTION_API_URL', value: 'https://ingestion-api.${internalDomain}' }
            { name: 'OPERATIONS_API_URL', value: 'https://operations-api.${internalDomain}' }
            { name: 'ASSISTANT_URL', value: 'https://agent.${internalDomain}' }
          ]
          resources: {
            cpu: json('0.25')
            memory: '0.5Gi'
          }
        }
      ]
    }
  }
}
