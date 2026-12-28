# Proposal

## Why

PETRA's services can only run against local containers today: the Kafka clients have no login or TLS settings, Blob and Cosmos need account keys, SQL has no retry handling, and the approval endpoints only work in the Development environment. These have to change before anything can be deployed to Azure, and they can be built and mostly tested locally without spending Azure credit.

This is the first of three changes: this one, then `deploy-platform-to-azure`, then `add-private-networking`.

## What Changes

- Kafka clients in .NET and Python accept security protocol, mechanism, username and password from configuration. With none set, they connect exactly as they do today.
- Blob and Cosmos clients use managed identity when no key or connection string is configured, and keep using keys when one is.
- SQL access retries transient failures, including the errors a paused serverless database returns while resuming. The four hand-written transactions are adapted so a retry repeats the whole unit of work.
- An explicit `Auth:Mode` setting replaces the "is this Development?" check on operator authentication. **BREAKING** for any Operations API deployment that sets no mode: it now refuses to start.
- All five .NET services and both Python services can export traces to Application Insights. Today only `Petra.Processing.Functions` can.
- The web image's nginx upstreams become configurable, with the current Kubernetes names as defaults.
- Compose, `dotnet run` and kind keep working with no new required settings.

## Capabilities

### New Capabilities

- `service-connectivity-configuration`: how each service finds and authenticates to its messaging, storage, database and upstream dependencies in local and cloud environments, and how it handles transient database failures.
- `operator-authentication-mode`: how the operator-facing API decides which authentication scheme is active, and what it does when none is chosen.
- `trace-export`: where each service sends its traces, and how that destination is selected.

### Modified Capabilities

None. The existing agent and CI specs describe behaviour this change does not alter.

## Impact

- **.NET**: `Petra.Infrastructure` (telemetry, Kafka, Azure clients, `DbContext` setup); `Program.cs` in all five services; the transactions in `FilesController`, `PaymentReceivedHandler` and `ApprovalService`.
- **Python**: `agents/petra_assistant` (Kafka consumer, telemetry) and `agents/compliance_reviewer` (telemetry).
- **Web**: `deploy/docker/nginx.conf`, `deploy/docker/Dockerfile.web`.
- **Deployment config**: `deploy/k8s/30-app-operations-api.yaml`, and its copy in the separate `petra-gitops` repo, which the pipeline does not sync automatically.
- **Dependencies**: `Azure.Identity` and the Azure Monitor exporter in `Petra.Infrastructure`; the Azure Monitor exporter in both Python projects.
- **Not included**: Entra ID sign-in, any Azure resource, and any pipeline change.
