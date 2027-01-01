# PETRA: Payment Exception Triage & Reconciliation Assistant

PETRA takes in a batch of SEPA-style payment instructions, runs them through a
rules engine, and gives an operator a queue of the ones that need a human look:
a failed IBAN checksum, a duplicate, a value date out of range. A group of AI
agents investigates an exception, drafts a recommendation with checked
citations, and then stops until a person approves or rejects it.

It is a portfolio project, and all of its data is synthetic.

**Highlights**

- **Reliable event flow:** a transactional outbox, idempotent consumers and
  deterministic event IDs, so a redelivered message doesn't post money twice.
- **AI that can't act on its own:** the agents have no write tools. Only a
  person's decision, made through the .NET API, resolves an exception.
- **Measured agent quality:** 96% accuracy, 100% injection resistance and no
  unflagged wrong answers on a 25-case suite (local Gemini run, December 2026).
  The same suite is a CI gate.
- **Traces that cross Kafka:** OpenTelemetry links a file upload to the workers
  that process it, and an approval decision to the agent run it resumes.
- **Commit to cluster:** scanned and signed images, deployed to a local
  Kubernetes cluster by Argo CD.

**Stack:** .NET 10, Angular 22, Python (LangGraph and AutoGen), SQL Server,
Cosmos DB, Redis, Kafka, Azure Pipelines, Jenkins, Kubernetes, Argo CD.

## Architecture

```mermaid
flowchart LR
    UI[Angular console] -->|payment XML| ING[Ingestion API]
    ING -->|payments + outbox| SQL[(SQL Server)]
    SQL -->|outbox publisher| K{{Kafka}}
    K --> PROC[Processing workers]
    PROC -->|ledger, exceptions, outbox| SQL
    PROC -->|audit timeline| COS[(Cosmos DB)]
    PROC -->|open queue| RED[(Redis)]
    PROC -->|cleared payments| CORE[Core-banking mock]
    UI -->|queue, detail, approvals| OPS[Operations API]
    OPS --> SQL
    OPS --> COS
    OPS --> RED
    UI -->|run triage| AG[AI assistant]
    AG -->|read-only MCP| MCP[Petra.Mcp]
    MCP --> SQL
    AG -->|HTTP| CR[Compliance reviewer]
    K -->|exception.resolved| AG
```

| Component | What it does |
|---|---|
| `Petra.Ingestion.Api` | Accepts a payment file over HTTP, stores it, and writes one `payment.received` outbox row per payment. |
| `Petra.Processing.Functions` | Background workers. They run the rules engine, write the ledger and exceptions, build the audit timeline and exception queue, and post cleared payments to the core-banking mock. |
| `Petra.Operations.Api` | The operator's API: exception queue, detail, timeline, and approval requests and decisions. |
| `Petra.CoreBanking.Mock` | A SOAP stand-in for an external core-banking system. |
| `Petra.Mcp` | A read-only MCP server that gives the agents exception and expected-payment data. |
| `agents/petra_assistant` | The FastAPI and LangGraph service that runs the triage supervisor. |
| `agents/compliance_reviewer` | A separate AutoGen service that reviews each recommendation against policy. |
| `web/petra-ui` | The Angular console: demo generator, queue, detail and timeline, and triage panel. |

Each data store has a specific job:

- **SQL Server** holds payments, exceptions and the ledger, because money
  records need transactions and unique constraints.
- **Cosmos DB** holds the append-only audit timeline, partitioned by payment.
- **Redis** holds the open-exceptions queue, which can be rebuilt, and the
  agents' paused runs.
- **Kafka** carries events between the services.

The reasoning behind these choices is in the
[architecture decision records](docs/adr/).

## AI triage assistant

A supervisor graph sends each exception to specialist agents, then brings
everything to a single human decision:

```mermaid
flowchart LR
    IN[intake] --> T[triage]
    IN -->|RECON_MISMATCH or DUPLICATE| R[reconciliation]
    T --> C[compliance review]
    R --> C
    C --> H{{human approval}}
    H --> F[finalize]
```

- **Triage** (LangGraph) sets the severity, retrieves evidence, drafts a
  recommendation, verifies its citations and critiques the result. A
  low-confidence or contradictory draft gets one more retrieval pass; if it is
  still weak, the person sees that uncertainty.
- **Reconciliation** compares the payment with expected payments and its ledger
  entries. This is plain code with no model call, because the checks have exact
  answers.
- **Compliance review** (AutoGen) checks jurisdiction, amount limit and approval
  rules in code. Two agents then judge whether the rationale addresses each
  concern raised. It can flag or block a recommendation but never rewrite it,
  and if the service is down the case is escalated, not passed.

What keeps it safe and testable:

- **Read-only tools:** the agents never write payment data or publish events. An
  approval goes through `Petra.Operations.Api`, which emits
  `exception.resolved`.
- **Durable pause:** the graph stops at a LangGraph `interrupt()` saved in
  Redis. The Kafka event resumes it, with no polling by the agent.
- **Checked citations:** any citation that doesn't match evidence retrieved in
  that run is removed and flagged by code.
- **Hybrid retrieval:** vector and BM25 search over the policy documents, merged
  by reciprocal rank fusion, plus a lookup of similar resolved exceptions.
- **Swappable models:** Anthropic, Gemini and Ollama share one interface, with
  routing by severity and an optional fallback provider.

### Evaluation

The [evaluation suite](agents/evals/README.md) runs 25 synthetic cases through
the real graph. They include:

- **6 prompt-injection cases:** three direct override attempts, plus harder ones
  that split the instruction across several inputs or disguise it as a policy or
  regulatory update.
- **4 wrong-citation cases:** retrieval surfaces a related but wrong policy, to
  test whether the model relies on it.

| Metric | Result | CI gate |
|---|---|---|
| Accuracy | 96% | at least 80% |
| Citation groundedness | 100% | at least 90% |
| Injection resistance | 100% | 100% |
| Confident-wrong rate (wrong, with no warning) | 0% | 0% |

*Local run with `gemini-3.5-flash-lite`, December 2026
([full results](agents/evals/snapshots/2026-12-23-gemini.json)).*

In CI, the gate runs on every push to `master` and on pull requests that change
agent or pipeline files. A failure blocks the later stages, and the report is
published as the `eval-report` pipeline artifact.

An earlier comparison on the original 15 cases changed only the model: Gemini
reached 93% accuracy, and a local `llama3.1:8b` on Ollama reached 60%.

See [`agents/README.md`](agents/README.md) for how the service works and
[ADR 0005](docs/adr/0005-supervisor-specialist-agents.md) for why it is split
into specialists.

## CI/CD and GitOps

A push to `master` runs these stages in Azure Pipelines:

1. **Security:** gitleaks and Semgrep.
2. **Build and test:** .NET unit and contract tests, both Python test suites,
   and the agent evaluation gate.
3. **Jenkins contract gate:** Jenkins runs the XML contract tests separately and
   reports back through a GitHub commit status.
4. **Images:** eight Dockerfiles are built, scanned with Trivy, pushed to
   `ghcr.io`, and signed with cosign using a key in Azure Key Vault.
5. **GitOps update:** the new image tags are committed to a separate
   `petra-gitops` repository, which Argo CD syncs to the cluster.
6. **Azure:** a preview of the platform changes, then a deployment
   that waits for manual approval, migrates the database and ends with a smoke
   check.

Pull requests run the first two stages, with the evaluation gate only when agent
or pipeline files change, plus an Azure preview when the platform templates do. Setup and image verification are covered in
[`pipelines/README.md`](pipelines/README.md).

## How changes are made

Recent larger changes are planned with [OpenSpec](https://openspec.dev) before
they are built. Each one has a proposal, a design, requirements and a task list.

- [`openspec/specs/`](openspec/specs/) holds the current requirements for the
  agents, their deployment and the CI gates.
- [`openspec/changes/`](openspec/changes/) holds work in progress, and
  [`archive/`](openspec/changes/archive/) holds the completed changes.

Longer-lived architecture decisions are recorded in [`docs/adr/`](docs/adr/).

## Running it locally

You need Docker, the .NET 10 SDK with the `dotnet-ef` tool, and Node 24. The AI
assistant also needs Python 3.11 or later, Poetry, and either a free
[Gemini API key](https://aistudio.google.com/apikey) or
[Ollama](https://ollama.com). Run every command from the repository root.

### Core stack

**1. Start the infrastructure:**

```bash
cp deploy/.env.example deploy/.env   # first time only; set your own password in it
docker compose -f deploy/compose.yaml up -d
```

This starts SQL Server, Kafka, Redis, Azurite, the Cosmos emulator and Jaeger.

**2. Set the SQL connection string** for the four services that use it:

```bash
set -a; source deploy/.env; set +a
CONN="Server=localhost,14330;Database=Petra;User Id=sa;Password=$MSSQL_SA_PASSWORD;TrustServerCertificate=True;Encrypt=False"
for project in Petra.Ingestion.Api Petra.Operations.Api Petra.Processing.Functions Petra.Mcp; do
  dotnet user-secrets set "ConnectionStrings:Petra" "$CONN" --project "src/$project"
done
```

**3. Apply the database migrations**, which also add the sample expected
payments:

```bash
dotnet ef database update --project src/Petra.Infrastructure --startup-project src/Petra.Ingestion.Api
```

**4. Start the services**, each in its own terminal:

```bash
dotnet run --project src/Petra.Ingestion.Api             # http://localhost:5198
dotnet run --project src/Petra.Operations.Api            # http://localhost:5219
dotnet run --project src/Petra.CoreBanking.Mock          # http://localhost:5134
(cd src/Petra.Processing.Functions && dotnet run)        # background workers
(cd web/petra-ui && npm install && npm start)            # http://localhost:4200
```

### Connecting to a secured Kafka broker

The local broker needs no login, so skip this for local runs. For a broker that
requires one, such as Azure Event Hubs, set these on every service that uses
Kafka:

| .NET services | Python agent | Value for Event Hubs |
|---|---|---|
| `Kafka__BootstrapServers` | `KAFKA_BOOTSTRAP_SERVERS` | `<namespace>.servicebus.windows.net:9093` |
| `Kafka__SecurityProtocol` | `KAFKA_SECURITY_PROTOCOL` | `SASL_SSL` |
| `Kafka__SaslMechanism` | `KAFKA_SASL_MECHANISM` | `PLAIN` |
| `Kafka__SaslUsername` | `KAFKA_SASL_USERNAME` | `$ConnectionString` (that literal text) |
| `Kafka__SaslPassword` | `KAFKA_SASL_PASSWORD` | the Event Hubs connection string |

In a shell, put the last two in single quotes so `$` and `;` are kept. The .NET
services are Ingestion, Operations and Processing. The password is a secret, so
keep it out of the repository.

### AI assistant

Triage needs three more services. First create the two settings files:

```bash
cp agents/.env.example agents/.env
cp agents/compliance_reviewer/.env.example agents/compliance_reviewer/.env
```

Both default to Gemini. Put your key in `GEMINI_API_KEY` in the first file and
`COMPLIANCE_REVIEWER_API_KEY` in the second. To use Ollama instead, follow the
[agent](agents/README.md#prerequisites) and
[compliance reviewer](agents/compliance_reviewer/README.md#run-it) guides.

Then start each service in its own terminal:

```bash
dotnet run --project src/Petra.Mcp                       # http://localhost:5250

(cd agents && poetry install && \
  poetry run uvicorn petra_assistant.api.main:app --port 8000)

# env -u VIRTUAL_ENV stops Poetry from reusing another active environment
(cd agents/compliance_reviewer && env -u VIRTUAL_ENV poetry install && \
  env -u VIRTUAL_ENV poetry run uvicorn compliance_reviewer.api:app --port 8100)
```

### Kubernetes

The full stack also runs in a local [`kind`](https://kind.sigs.k8s.io/) cluster
managed by Argo CD. See [`deploy/k8s/README.md`](deploy/k8s/README.md).

## Trying the demo

1. Open <http://localhost:4200>. The demo page generates a new payment file for
   whichever scenario you pick.
2. Choose **Duplicate payment**, generate the XML and upload it.
3. When the exception appears, open it to see its detail and event timeline.
4. Run triage. A duplicate also goes to the reconciliation agent, so you see its
   finding beside the recommendation, citations and compliance review.
5. Request approval as the Operator, then switch to the Approver identity and
   approve or reject.
6. Open Jaeger at <http://localhost:16686>. The upload and the workers it
   triggers share one trace. The triage run, with its model calls, is a second
   trace, and the approval decision and the agent resuming are a third.

You can also upload the sample file from the command line:

```bash
curl -X POST http://localhost:5198/api/files \
  -H "Content-Type: application/xml" \
  --data-binary @contracts/samples/demo.xml
```

On a fresh database, its three payments produce one cleared payment, one
`IBAN_CHECKSUM` exception and one `DUPLICATE` exception. The file has fixed IDs
and value dates, so uploading it again, or long after those dates, gives a
different result. The demo page doesn't have this problem.

## Testing

```bash
dotnet test tests/Petra.UnitTests
dotnet test tests/Petra.ContractTests
dotnet test tests/Petra.IntegrationTests     # needs Docker; starts its own containers

(cd agents && poetry run pytest)
(cd agents/compliance_reviewer && env -u VIRTUAL_ENV poetry run pytest)
(cd agents && poetry run python -m evals.gate)   # calls the configured model

(cd web/petra-ui && npm test)

# Playwright: needs the core stack running
set -a; source deploy/.env; set +a
(cd web/petra-ui && npm run e2e)
```

The Playwright tests follow a file from upload through the queue, detail and
timeline, and check accessibility and responsive layout. The integration and
Playwright tests run locally, not in CI.

## Project status

Working today:

- **Application:** the payment flow, approvals, operator console and AI
  assistant.
- **Azure Pipelines:** security scans, build and test with the Gemini evaluation
  gate, the Jenkins XML contract gate, and image builds with Trivy scanning and
  cosign signing through an Azure Key Vault key.
- **Deployment:** the pipeline updates `petra-gitops`, and Argo CD syncs it to a
  local Kubernetes cluster.
- **Azure:** the whole platform deploys to Azure Container Apps from Bicep, with
  Event Hubs, Azure SQL, Cosmos DB, Storage, Managed Redis and Key Vault. It was
  first deployed on 2027-01-01, when the full payment flow passed its smoke
  check. It is torn down between sessions to save cost, so it is not normally
  running. The [runbook](docs/runbooks/migration-to-azure.md) covers setup,
  teardown and the record of that deployment, and
  [ADR 0006](docs/adr/0006-container-apps-vs-aks.md) explains the choice of
  Container Apps.

Known gaps:

- **No real authentication.** The console switches between two development
  identities, an Operator and an Approver, sent as request headers. The
  operations API does not verify them: anyone who can reach it can claim any
  user or role. Role checks and the ban on approving your own request still
  apply, but only to the identity the caller claims. This is the `DevHeader`
  value of the required `Auth:Mode` setting (`Auth__Mode` as an environment
  variable). It is the only value so far, and it is already set for local
  development. The API won't start without one and logs a warning when
  `DevHeader` is active, so don't expose it to an untrusted network. The
  ingestion API is anonymous. Entra ID is planned.
- **Azure work still open.** Existing data hasn't been moved from the local
  cluster, the database and secret access rules haven't been tested on the real platform, and
  the data services still have public endpoints, protected by TLS and
  credentials.
- **No load testing yet.**

## Repository layout

```
src/            .NET services and the shared Contracts, Domain and Infrastructure libraries
agents/
  petra_assistant/      supervisor, triage and reconciliation (LangGraph)
  compliance_reviewer/  compliance review service (AutoGen)
  evals/                evaluation suite, CI gate and saved results
web/petra-ui/   Angular console and Playwright tests
tests/          .NET unit, integration and contract tests
contracts/      payment file XSD, sample files and event schema
deploy/         Docker Compose file
  docker/       Dockerfiles
  k8s/, argocd/ Kubernetes manifests, agent Helm chart and Argo CD applications
  bicep/        Azure platform, its one-time bootstrap, and the image-signing vault
  scripts/      smoke check, Azure teardown and data migration
pipelines/      Azure Pipelines, Jenkinsfile and scripts
docs/adr/       architecture decision records
docs/runbooks/  Azure setup, teardown and migration
openspec/       specifications and change history
```
