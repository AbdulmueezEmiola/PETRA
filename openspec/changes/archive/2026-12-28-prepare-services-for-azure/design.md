# Design

## Context

See `proposal.md` for motivation. Current state, checked in the code:

- `ProducerConfig`/`ConsumerConfig` are built inline in three `Program.cs` files, and `kafka_resume.py` builds its own. All set only the bootstrap server.
- `CosmosClient(endpoint, key)` is built in `Operations.Api` and `Processing.Functions`. `BlobServiceClient(connectionString)` is built in `Ingestion.Api`.
- `Microsoft.Data.SqlClient` 6.1.8 already brings in `Azure.Identity`, so SQL managed identity needs only a different connection string.
- Manual transactions: `FilesController`, `PaymentReceivedHandler`, and two in `ApprovalService`. EF Core rejects user-started transactions when a retrying execution strategy is on, unless they run inside that strategy.
- `Operations.Api` registers `DevAuthenticationHandler` only when `IsDevelopment()`. Its controllers carry `[Authorize]`, so in any other environment they fail for lack of a scheme.
- `OtelSetup` always exports OTLP over HTTP. The Azure Monitor exporter is referenced only by `Processing.Functions`.
- `nginx.conf` hardcodes `*.petra.svc.cluster.local` and forwards the browser's `Host` header.

## Goals / Non-Goals

**Goals:**
- One image per service runs in compose, kind and Azure, selected only by configuration.
- Leaving the new settings out preserves today's local behaviour, apart from the explicit auth mode.

**Non-Goals:**
- Managed identity for Kafka or Redis (see Decisions).
- Changing the approval rules, the event contracts or the database schema.
- Proving managed identity or Event Hubs login against real Azure. That happens in `deploy-platform-to-azure`.

## Decisions

**Kafka uses SASL/PLAIN over TLS, set through configuration.**
Event Hubs accepts a connection string as the SASL password. This is plain configuration in both client libraries and can be tested against a local SASL-enabled broker. The password will come from Key Vault. Alternative: OAUTHBEARER with managed identity, which removes the stored secret but needs token-refresh callbacks in .NET and Python that cannot be tested locally. Recorded as a follow-up.

**One shared Kafka settings helper in `Petra.Infrastructure`.**
Six client registrations across three services need the same settings. A single helper that applies `Kafka:SecurityProtocol`, `Kafka:SaslMechanism`, `Kafka:SaslUsername` and `Kafka:SaslPassword` avoids missing one. Python reads equivalent `KAFKA_*` variables.

**Presence of a key selects the credential type for Blob and Cosmos.**
A configured connection string or key wins; otherwise the client uses the service endpoint with `DefaultAzureCredential`. Blob gains a `BlobStorage:ServiceUri` setting. Alternative: an explicit credential-mode setting, rejected as a second value that could contradict the first. With neither a key nor an endpoint, startup fails with a message naming the missing settings. The Azurite default stays, but only in Development.

**Containers and databases are not created by the app in Azure.**
Cosmos auto-creation is already off outside Development, and the managed-identity data role cannot create containers. Blob container creation stays, because it is harmless when the container exists and the data role allows it.

**SQL retries through EF Core's execution strategy, with each transaction wrapped.**
Each of the four units of work runs inside the strategy and clears the change tracker at the start of every attempt, so a retry never replays half-tracked state. Generated IDs are created outside the retried block, so attempts reuse them. If a commit succeeds but its acknowledgement is lost, the existing unique constraints and Inbox detect the repeat. Tests must cover this case for uploads and approvals, because the caller should get the original result rather than a misleading conflict.
Alternative: retry only on opening the connection, which misses failures in the middle of a transaction.

**`Auth:Mode` is required, with `DevHeader` as the only value for now.**
An unset or unknown mode stops startup with a clear message. `appsettings.Development.json` sets `DevHeader`, so local runs and tests need no new setup. The header scheme becomes possible outside Development only by deliberate choice, while other Development-only behaviour, such as the Cosmos certificate bypass, stays tied to the environment. A startup warning states that the mode does not verify identity. Alternative: run Azure as Development, rejected because it also enables unrelated bypasses.

**Direct Azure Monitor exporters, selected by `APPLICATIONINSIGHTS_CONNECTION_STRING`.**
The Container Apps managed OpenTelemetry agent accepts only gRPC, while every service here exports over HTTP, and it runs as a single replica. Exporting directly avoids both. Rules: with the connection string set, export to Application Insights; with an OTLP endpoint explicitly set, export there; with both, do both; with neither, keep today's `localhost:4318` default. Sampling is set to keep every trace, because demo traffic is tiny and a missing span would break the end-to-end trace.

**nginx uses the image's built-in environment template support.**
`nginx.conf` becomes a template with one variable per upstream, defaulted in the Dockerfile to today's Kubernetes addresses, so the kind manifests do not change. Substitution is limited to those variables so nginx's own `$uri` and `$host` are untouched. The `Host` header changes to the upstream's own name, because Container Apps routes on it; Kubernetes Services ignore it. The `/triage` read timeout is raised, since triage waits on several model calls.

## Risks / Trade-offs

- [A retried transaction could duplicate work] → IDs fixed before the retried block, tracker cleared per attempt, and tests that force a failure before and after commit.
- [The `petra-gitops` manifests are a separate copy] → The Development settings file inside the image supplies `Auth:Mode`, so kind keeps working before that repo is updated. A task still updates it.
- [The Python Azure Monitor exporter may not support the pinned OpenTelemetry 1.46.1] → Check the version resolution first. If it conflicts, align the OpenTelemetry versions in both projects together.
- [Header auth can now run outside Development] → Requires an explicit setting, logs a warning, and is paired with an IP allowlist in the next change.
- [Managed identity stays unproven until Azure] → Unit tests check which credential type is chosen; the next change tests real access.

## Migration Plan

1. Land the changes in the order in `tasks.md`; each group leaves local setups working.
2. Update the Operations API manifest in `petra-gitops`.
3. Rollback is a normal revert. There are no schema or data changes.
