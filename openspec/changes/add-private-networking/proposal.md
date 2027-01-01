# Proposal

## Why

`deploy-platform-to-azure` gives every managed service a public endpoint protected only by TLS and credentials. A bank would expect network isolation as well, and adding it after the platform works publicly keeps network faults separate from application faults.

Depends on `deploy-platform-to-azure`.

## What Changes

- A virtual network, with the Container Apps environment attached to it.
- Private endpoints and private DNS for SQL, Cosmos DB, Storage, Event Hubs, Azure Managed Redis and the platform Key Vault.
- Public network access switched off on those six services.
- A `networkMode` parameter that selects public or private. Private becomes the default.
- **BREAKING** for operators: direct connections from a laptop to the data services stop working, so data maintenance runs as jobs inside the network.
- The Container Apps environment is replaced, which means a short outage and a new web address. The data services and their data stay.
- The runbook and ADR 0006 cover the private design, the switch and its rollback.

## Capabilities

### New Capabilities

- `azure-network-isolation`: which platform services are reachable from where, how services find each other privately, and how the platform switches between public and private modes.

### Modified Capabilities

None. The requirements in `azure-platform`, `azure-deployment-pipeline` and `azure-platform-teardown` still hold and are checked again in private mode.

## Impact

- **Templates**: a new network module, a private endpoint module, and changes to the data, vault and environment modules in `deploy/bicep/platform/`.
- **Operations**: teardown must also remove the network resources; the runbook gains a way to run maintenance inside the network.
- **Cost**: a small hourly charge for each private endpoint, plus networking charges for the environment.
- **Unchanged**: application code; `web` stays public behind the IP allowlist; the signing vault stays public because Microsoft-hosted pipeline agents use it.
- **Not included**: private access to Application Insights, a web application firewall, outbound traffic filtering, and self-hosted pipeline agents.
