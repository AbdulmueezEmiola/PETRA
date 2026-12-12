# PETRA — Payment Exception Triage & Reconciliation Assistant

PETRA ingests a batch of SEPA-style payment instructions, runs them through a
rules engine, and gives an operator a queue of the ones that need a human
look — a failed IBAN checksum, a duplicate, a value date out of range — each
with a full audit timeline back to the original event.

It's a portfolio project built sprint by sprint; see [Project status](#project-status)
for what's real today versus what's still ahead.

## Architecture

| Component | What it does |
|---|---|
| `Petra.Ingestion.Api` | Accepts a payment file over HTTP, persists it, writes a `payment.received` outbox row per payment. |
| `Petra.Processing.Functions` | A set of background workers: consumes `payment.received`, runs the rules engine, publishes `payment.cleared` / `exception.raised`; projects the audit trail into Cosmos, the exception queue into Redis, and posts cleared payments to the core-banking mock. |
| `Petra.Operations.Api` | Read API for the operator: the exception queue, an exception's detail, its timeline. |
| `Petra.CoreBanking.Mock` | A stand-in for an external core-banking system that cleared payments get posted to. |
| `web/petra-ui` | The Angular operator console: the exception queue and a detail/timeline view. |

Data stores, and why each one: SQL Server holds payments, exceptions, and
the ledger (money records need transactions and unique constraints); Cosmos
DB holds the append-only audit timeline, keyed by payment; Redis holds the
open-exceptions queue as a fast, rebuildable projection; Kafka carries the
event stream between the API and the workers. The reasoning for each of
these, plus the transactional-outbox and idempotent-consumer patterns that
make the event flow reliable under at-least-once delivery, is written up in
[`docs/adr/`](docs/adr/).

## Running it locally

Needs Docker, the .NET 10 SDK, and Node.

**1. Start the infrastructure:**

```bash
cd deploy
cp .env.example .env   # if you don't already have one — sets MSSQL_SA_PASSWORD
docker compose up -d
```

This brings up SQL Server (`localhost:14330`), Kafka (`localhost:9092`),
Redis (`localhost:6379`), Azurite (`localhost:10000-10002`), and the Cosmos
emulator (`localhost:8081`).

**2. Apply database migrations:**

```bash
dotnet ef database update --project src/Petra.Infrastructure --startup-project src/Petra.Ingestion.Api
```

**3. Configure the SQL connection string.** `Petra.Ingestion.Api` and
`Petra.Processing.Functions` read it from user secrets:

```bash
CONN="Server=localhost,14330;Database=Petra;User Id=sa;Password=<MSSQL_SA_PASSWORD from deploy/.env>;TrustServerCertificate=True;Encrypt=False"
dotnet user-secrets set "ConnectionStrings:Petra" "$CONN" --project src/Petra.Ingestion.Api
dotnet user-secrets set "ConnectionStrings:Petra" "$CONN" --project src/Petra.Processing.Functions
```

**4. Start the four backend services**, each in its own terminal:

```bash
dotnet run --project src/Petra.Ingestion.Api                        # http://localhost:5198
ConnectionStrings__Petra="$CONN" dotnet run --project src/Petra.Operations.Api   # http://localhost:5219
cd src/Petra.Processing.Functions && dotnet run                      # background workers, no HTTP port
dotnet run --project src/Petra.CoreBanking.Mock                      # http://localhost:5134
```

`Petra.Operations.Api` has no user-secrets store, so its connection string
has to be passed as the `ConnectionStrings__Petra` environment variable
(the double underscore is .NET config's way of writing `ConnectionStrings:Petra`)
rather than configured once with `dotnet user-secrets`.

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
MSSQL_SA_PASSWORD=<see deploy/.env> npm run e2e   # Playwright; needs the full stack above already running
```

The Playwright suite (`web/petra-ui/e2e/`) drives the real app in a browser:
`operator-path.spec.ts` uploads a file through the real Ingestion API and
checks the result all the way through the queue, detail, and timeline;
`accessibility.spec.ts` runs axe-core against both pages and checks for
page-level horizontal overflow at mobile/tablet/desktop widths.

## Project status

Working end to end today: file upload, the rules engine, the exception
queue and detail/timeline views, and the automated test suites above.

Known gaps:
- No real authentication — the dev-header scheme above is a stand-in.
- Nothing yet records a local ledger entry when a payment clears;
  `CoreBankingPosterHost` posts it to the core-banking mock, but that's a
  one-way notification today, not a reconciled ledger write.
- Not yet deployed to Azure — the ADRs describe the intended cloud
  equivalents (Event Hubs, Cosmos DB proper) but the current setup is
  local-only.

## Repo layout

```
src/            Petra.Ingestion.Api, Petra.Processing.Functions, Petra.Operations.Api,
                Petra.CoreBanking.Mock, and the shared Domain/Infrastructure/Contracts libraries
tests/          Petra.UnitTests, Petra.IntegrationTests
web/petra-ui/   Angular operator console, plus its Playwright e2e/ suite
contracts/      The payment file XSD, a sample file, and an event JSON schema
deploy/         docker-compose.yaml for local infrastructure
docs/adr/       Architecture decision records
```
