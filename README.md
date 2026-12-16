# PETRA — Payment Exception Triage & Reconciliation Assistant

PETRA ingests a batch of SEPA-style payment instructions, runs them through a
rules engine, and gives an operator a queue of the ones that need a human
look — a failed IBAN checksum, a duplicate, a value date out of range — each
with a full audit timeline back to the original event. A LangGraph-based AI
assistant then investigates each one, drafts a cited recommendation, and
pauses for a human's Approve/Reject decision — see
[AI triage assistant](#ai-triage-assistant).

It's a portfolio project built sprint by sprint; see [Project status](#project-status)
for what's real today versus what's still ahead.

## Architecture

| Component | What it does |
|---|---|
| `Petra.Ingestion.Api` | Accepts a payment file over HTTP, persists it, writes a `payment.received` outbox row per payment. |
| `Petra.Processing.Functions` | A set of background workers: consumes `payment.received`, runs the rules engine, publishes `payment.cleared` / `exception.raised`; projects the audit trail into Cosmos, the exception queue into Redis, and posts cleared payments to the core-banking mock. |
| `Petra.Operations.Api` | Read API for the operator: the exception queue, an exception's detail, its timeline. |
| `Petra.CoreBanking.Mock` | A stand-in for an external core-banking system that cleared payments get posted to. |
| `Petra.Mcp` | Read-only MCP server over exception/payment data (`get_exception`, `list_open_exceptions`, and a semantic-memory tool over resolved exceptions) — the operational data source for the AI assistant below. |
| `web/petra-ui` | The Angular operator console: exception queue, detail/timeline view, and a triage panel that drives the AI assistant. |
| `agents/petra_assistant` | A FastAPI + LangGraph service: investigates an open exception, drafts a recommendation with verified citations, and pauses for human approval. See [AI triage assistant](#ai-triage-assistant) below. |

Data stores, and why each one: SQL Server holds payments, exceptions, and
the ledger (money records need transactions and unique constraints); Cosmos
DB holds the append-only audit timeline, keyed by payment; Redis holds the
open-exceptions queue as a fast, rebuildable projection, and also backs the
AI assistant's durable LangGraph checkpoints; Kafka carries the event stream
between the API, the workers, and the assistant's resume path. The
reasoning for each of these, plus the transactional-outbox and
idempotent-consumer patterns that make the event flow reliable under
at-least-once delivery, is written up in [`docs/adr/`](docs/adr/).

## AI triage assistant

A second service, under [`agents/`](agents/), investigates each open
exception and drafts a recommended action for a human to approve — it's the
part of PETRA aimed at agentic-AI engineering specifically, not just the
.NET/Angular vertical slice above.

```
classify_severity -> retrieve_context -> draft_recommendation -> verify_citations -> critique -> human_approval (interrupt) -> finalize
                                                ^                                        |
                                                +---- low confidence / contradiction -----+
```

- **Orchestration**: a 7-node LangGraph graph, not a prompt-and-a-tool-loop —
  including a real retry edge (`critique` sends a low-confidence or
  contradictory draft back through `retrieve_context` for another pass
  before it ever reaches a human).
- **Retrieval**: hybrid search (Chroma vector + BM25, fused by reciprocal
  rank fusion) over a synthetic policy corpus, plus live operational data
  and a semantic-memory lookup over resolved exceptions via `Petra.Mcp`.
- **Verification, not trust**: `verify_citations` is a programmatic check —
  every citation must point at evidence actually retrieved that run, or it's
  stripped and flagged, not silently kept.
- **No write tool, anywhere.** Every tool and retrieval call is read-only.
  The only state change is a human clicking Approve/Reject in the Angular
  triage panel, which goes through the existing `.NET` approval endpoints
  (SQL + outbox) and emits `exception.resolved` — the agent never writes to
  SQL or Kafka itself.
- **A genuine `interrupt()`**, checkpointed to Redis so a paused run survives
  a process restart, and resumed by a background Kafka consumer reacting to
  the real `exception.resolved` event — not polled.
- **Multi-provider**: three real model providers (Anthropic, Ollama,
  Gemini) behind one interface, with per-severity-tier routing and automatic
  fallback on timeout/error.
- **Observability**: an OpenTelemetry span per graph node, tool call, and
  model call (GenAI semantic conventions), exported to a local Jaeger
  container — and a real cross-service trace, not just the agent's own:
  every `.NET` service now exports to the same Jaeger container, and a W3C
  `traceparent` rides the outbox row into each Kafka message header and
  back out on the consumer side, so a trace started by an HTTP request
  (upload, or an approval decision) is still one connected trace by the
  time it reaches the agent's own spans.
- **Evaluation, not vibes**: [`agents/evals/`](agents/evals/) runs 15
  synthetic cases — including 3 prompt-injection attempts — through the real
  graph and reports accuracy, citation groundedness, injection resistance,
  and a confident-wrong rate, gated by [`gate.py`](agents/evals/gate.py).
  Measured result swapping the model provider with everything else held
  fixed: **93% accuracy / 100% injection resistance on Gemini vs. 60%
  accuracy / 67% injection resistance on Ollama** — details in
  [`agents/evals/README.md`](agents/evals/README.md).

Full design notes, the prerequisites, and how to run it are in
[`agents/README.md`](agents/README.md).

## Running it locally

Needs Docker, the .NET 10 SDK, and Node.

**1. Start the infrastructure:**

```bash
cp deploy/.env.example deploy/.env   # if you don't already have one — sets MSSQL_SA_PASSWORD
(cd deploy && docker compose up -d)
```

This brings up SQL Server (`localhost:14330`), Kafka (`localhost:9092`),
Redis (`localhost:6379`), Azurite (`localhost:10000-10002`), and the Cosmos
emulator (`localhost:8081`).

**2. Apply database migrations:**

```bash
dotnet ef database update --project src/Petra.Infrastructure --startup-project src/Petra.Ingestion.Api
```

**3. Configure the SQL connection string**, read from user secrets by all
three services that need one:

```bash
set -a; source deploy/.env; set +a
CONN="Server=localhost,14330;Database=Petra;User Id=sa;Password=$MSSQL_SA_PASSWORD;TrustServerCertificate=True;Encrypt=False"
dotnet user-secrets set "ConnectionStrings:Petra" "$CONN" --project src/Petra.Ingestion.Api
dotnet user-secrets set "ConnectionStrings:Petra" "$CONN" --project src/Petra.Operations.Api
dotnet user-secrets set "ConnectionStrings:Petra" "$CONN" --project src/Petra.Processing.Functions
```

**4. Start the four backend services**, each in its own terminal:

```bash
dotnet run --project src/Petra.Ingestion.Api              # http://localhost:5198
dotnet run --project src/Petra.Operations.Api              # http://localhost:5219
cd src/Petra.Processing.Functions && dotnet run             # background workers, no HTTP port
dotnet run --project src/Petra.CoreBanking.Mock              # http://localhost:5134
```

**5. Start the UI:**

```bash
cd web/petra-ui
npm install
npm start
```

Open `http://localhost:4200/queue`. The dev proxy (`proxy.conf.json`) routes
`/api/files` to Ingestion.Api and `/api/exceptions` to Operations.Api; a
dev-only auth interceptor attaches the headers Operations.Api's
`DevAuthenticationHandler` expects (`X-Dev-User`, `X-Dev-Role`) — there's no
real login yet.

## Walking through the demo

Upload the sample payment file (it has three payments: one clean, one with
a bad IBAN checksum, one a duplicate of the clean one):

```bash
curl -X POST http://localhost:5198/api/files \
  -H "Content-Type: application/xml" \
  --data-binary @contracts/samples/demo.xml
```

Within a few seconds the rules engine processes all three. Open
`http://localhost:4200/queue` and you should see two open exceptions:
`IBAN_CHECKSUM` and `DUPLICATE`. Click into either one for its detail and
full event timeline.

Note: uploading the literal `demo.xml` a second time within 7 days will hit
`DuplicateRule`'s cross-file dedupe window (and the file-identity check) and
no longer reproduce the clean "1 cleared, 2 exceptions" result. The
Playwright test in `operator-path.spec.ts` works around this by reusing
`demo.xml`'s shape with a fresh file ID, payment IDs, and value date on
every run, so it stays repeatable without needing a database reset.

## Testing

```bash
dotnet test tests/Petra.UnitTests
dotnet test tests/Petra.IntegrationTests   # spins up its own containers via Testcontainers

cd web/petra-ui
npm test                                    # Vitest unit/component tests
set -a; source ../../deploy/.env; set +a
npm run e2e   # Playwright; needs the full stack above already running
```

The Playwright suite (`web/petra-ui/e2e/`) drives the real app in a browser:
`operator-path.spec.ts` uploads a file through the real Ingestion API and
checks the result all the way through the queue, detail, and timeline;
`accessibility.spec.ts` runs axe-core against both pages and checks for
page-level horizontal overflow at mobile/tablet/desktop widths.

## Running it on Kubernetes

The same stack also runs as containers in a local [`kind`](https://kind.sigs.k8s.io/)
cluster, synced by Argo CD — every infra container above plus all five .NET
services, the UI, and the agent, as plain Kubernetes manifests and one Helm
chart (the agent, since it's this project's Kafka-consumer component). See
[`deploy/k8s/README.md`](deploy/k8s/README.md) for how to bring it up from
scratch and how the GitOps sync loop was verified.

## Project status

Working end to end today: file upload, the rules engine, the ledger, the
exception queue and detail/timeline views, maker-checker approvals, the
full AI triage assistant above (orchestration, retrieval, verification,
multi-provider routing/fallback, observability, and a gated evaluation
suite), and the automated test suites for all of it.

Known gaps:
- No real authentication — the dev-header scheme above is a stand-in (now a
  two-persona switcher, Operator/Approver, but still a stub, not Entra ID).
- Not yet deployed to Azure — the ADRs describe the intended cloud
  equivalents (Event Hubs, Managed Redis, Azure AI Search) but the current
  setup, including the AI assistant, is local-only. Containers, CI/CD, and
  the Azure cutover are the next and final sprint.

## Repo layout

```
src/            Petra.Ingestion.Api, Petra.Processing.Functions, Petra.Operations.Api,
                Petra.CoreBanking.Mock, Petra.Mcp, and the shared Domain/Infrastructure/Contracts libraries
agents/         petra_assistant/ (the LangGraph triage service) and evals/ (the gated eval suite)
tests/          Petra.UnitTests, Petra.IntegrationTests
web/petra-ui/   Angular operator console (queue, detail/timeline, triage panel, demo generator), plus Playwright e2e/
contracts/      The payment file XSD, a sample file, and an event JSON schema
deploy/         docker-compose.yaml for local infrastructure
docs/adr/       Architecture decision records
```
