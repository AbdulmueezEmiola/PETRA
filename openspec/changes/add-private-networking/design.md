# Design

## Context

See `proposal.md` for motivation. Constraints:

- A Container Apps environment's network is fixed when it is created, and the subscription allows only one environment. Moving into a network therefore means deleting the environment first.
- The migration and smoke checks already run as jobs inside the environment, and the pipeline writes vault secrets through the management API. Neither needs a public data endpoint.
- Microsoft documents using private endpoints with Container Apps' Key Vault references only briefly, and users report intermittent failures. A community answer says Container Apps is not covered by the vault's trusted-services bypass.

## Goals / Non-Goals

**Goals:**
- No route from the internet to any data service or the platform vault.
- The same templates still deploy the public mode, for comparison and rollback.

**Non-Goals:**
- Filtering outbound traffic. The agents still call Gemini over the internet.
- Private access to Application Insights, which needs an Azure Monitor private link scope. Recorded as a known gap.

## Decisions

**One virtual network with two subnets.**
One subnet is delegated to the Container Apps environment and one holds the private endpoints. No firewall, gateway or peering, since nothing else connects to the network.

**A reusable private endpoint module.**
Each service gets an endpoint, a DNS zone linked to the network, and a zone group:

| Service | Endpoint type | DNS zone |
|---|---|---|
| Azure SQL | `sqlServer` | `privatelink.database.windows.net` |
| Cosmos DB | `Sql` | `privatelink.documents.azure.com` |
| Storage | `blob` | `privatelink.blob.core.windows.net` |
| Event Hubs | `namespace` | `privatelink.servicebus.windows.net` |
| Managed Redis | `redisEnterprise` | `privatelink.redis.azure.net` |
| Key Vault | `vault` | `privatelink.vaultcore.azure.net` |

Services keep their normal host names, so application settings do not change. The Redis zone differs from the one for the older Enterprise product. The Event Hubs row is checked against Microsoft's table during implementation.

**Applications depend explicitly on the endpoints and DNS.**
Container Apps reads vault secrets when an app is created. Without the dependency, apps can be created before the vault is privately reachable and fail.

**Test private vault access first.**
This is the least certain part, so it is tested alone before the other services change. If it proves unreliable, the vault keeps public access restricted to the environment's outbound address, and the spec and runbook are updated to record that exception. The five data services go private either way.

**Switch by replacing the environment and keeping the data.**
```
stop uploads -> drain events -> delete apps and environment
  -> deploy with networkMode=private -> smoke check -> reopen
```
The environment's name includes the mode, so the two are never confused. Alternative: a full teardown and redeployment, which is simpler but loses the migrated data.

**Public access is switched off in the same deployment that adds the endpoints.**
The apps do not exist at that point, so there is no benefit in a period with both.

**Prove isolation from both sides.**
A job inside the network checks that each service name resolves to a private address and accepts a connection. A script outside checks that each service refuses. A smoke check alone would also pass if public access had been left on.

## Risks / Trade-offs

- [Vault references fail in private mode] → Tested first, with the fallback above.
- [A DNS mistake looks like an application fault] → The inside check runs before the apps are deployed and names the service that fails.
- [The environment is slow to delete and blocks its replacement] → The switch waits until the environment count is zero.
- [The new web address breaks saved links] → The deployment prints it, and the runbook mentions it.
- [Data repair from a laptop is no longer possible] → The runbook gives a job-based method, and a temporary return to public mode as a last resort.
- [The student subscription may refuse some network resources] → A what-if and a small test deployment come first.

## Migration Plan

1. Register the `Microsoft.Network` provider if needed and test private vault access.
2. Keep evidence of public mode for the before-and-after comparison.
3. Make the switch described above, starting from a working public deployment.
4. **Rollback**: delete the private environment and deploy with `networkMode=public`. Data stays in place.
