# petra-assistant

PETRA's AI triage assistant: a LangGraph supervisor that sends an open payment
exception to specialist agents, drafts a recommended action, and pauses for a
human's real Approve/Reject decision.

## Graph shape

The supervisor (`petra_assistant/graph.py`):

```
intake -+-> triage ------------------------------------+-> compliance_review -> human_approval (interrupt) -> finalize
        |                                              |
        +-> reconciliation ----------------------------+
            (RECON_MISMATCH and DUPLICATE only)
```

The triage specialist, a subgraph (`petra_assistant/triage_graph.py`):

```
classify_severity -> retrieve_context -> draft_recommendation -> verify_citations -> critique -> done
                            ^                                                           |
                            +------ low confidence / contradiction (one retry) ---------+
```

- **Reconciliation** is deterministic: it compares the payment with expected payments
  and its ledger entries, with no model call.
- **Compliance review** calls the separate AutoGen service in
  [`compliance_reviewer/`](compliance_reviewer/README.md) over HTTP. If that service
  fails or times out, the run is escalated to the human, never treated as a pass.
- The supervisor owns the only human gate, whichever specialists ran. See
  [ADR 0005](../docs/adr/0005-supervisor-specialist-agents.md).
- No write tool anywhere. Every MCP tool and retrieval call is read-only; the only
  state change is a human's decision through the existing `.NET` `ApprovalsController`,
  which this service never calls directly.
- `human_approval` is a genuine LangGraph `interrupt()`, checkpointed to Redis so a
  paused run survives a restart.
- Resume is event-driven, not polled: a background Kafka consumer
  (`api/kafka_resume.py`) reads the same `exception.resolved` topic the rest of PETRA
  already publishes to, and resumes the matching paused thread when a human actually
  decides.
- Every agent, node, MCP tool call, and model call emits an OpenTelemetry span (model
  calls use GenAI semantic conventions - `gen_ai.system`, `gen_ai.request.model`,
  `gen_ai.usage.*`), exported to the local Jaeger container. Trace context also crosses
  service boundaries: the Kafka resume continues the `.NET` side's trace through the
  message's `traceparent` header, and the compliance-reviewer call carries the same
  header over HTTP.

## Prerequisites

- `Petra.Mcp` running (read-only MCP server over the exception/payment data).
- Redis, Kafka, and the `.NET` stack's SQL database up (`docker compose -f
  ../deploy/compose.yaml up -d` from the repo root, plus the `.NET` services).
- The compliance reviewer running on port 8100 (see
  [its README](compliance_reviewer/README.md#run-it)). Without it, triage still runs, but
  every case is escalated.
- A model provider, picked by `PETRA_MODEL_PROVIDER` in `.env`:
  - `ollama` (used if the variable is unset) - free, fully local. Install [Ollama](https://ollama.com),
    then `ollama pull llama3.1:8b` (or set `OLLAMA_MODEL` to another model you've
    pulled). No API key needed.
  - `anthropic` - needs an Anthropic Console account with API credit
    (`ant auth login`, or set `ANTHROPIC_API_KEY`). Separate from a claude.ai
    subscription.
  - `gemini` (set in `.env.example`) - free, hosted. Get a free API key at
    [aistudio.google.com/apikey](https://aistudio.google.com/apikey) and set
    `GEMINI_API_KEY`. Added to get a real hosted-model latency number next to
    the local Ollama one, without spending anything.
  - Optionally, set `PETRA_MODEL_FALLBACK_PROVIDER` to a second provider name
    to fall back to if the primary times out (`PETRA_PROVIDER_TIMEOUT_SECONDS`,
    default 60) or errors - unset by default, same single-provider behavior
    as before this existed.

## Run it

```bash
poetry install
cp .env.example .env   # selects Gemini; add your GEMINI_API_KEY, or switch provider
poetry run uvicorn petra_assistant.api.main:app --reload --port 8000
```

- `POST /triage/{exceptionId}` — starts (or continues) a triage run for an open
  exception. Returns `{"status": "paused", "pending_approval": {...}}` once it
  reaches `human_approval`.
- `GET /triage/{exceptionId}` — reads a run's current status without re-running it.

The run only ever resumes when a human approves/rejects the matching exception
through the existing `.NET` approval endpoints, which publish `exception.resolved`;
this service's background consumer picks that up and the graph continues to
`finalize`.

With the `jaeger` service up (`docker compose -f ../deploy/compose.yaml up -d
jaeger`), watch a run's spans at <http://localhost:16686> - search for service
`petra-assistant`.

## Tests

```bash
poetry run pytest
```

`tests/test_citation_verifier.py` is a pure unit test of the programmatic citation
check. `tests/test_graph_smoke.py` drives a fake exception through every node to the
`human_approval` interrupt, confirms the run is genuinely paused (checked against an
in-memory checkpointer, not Redis), then resumes it with the same payload shape
`kafka_resume.py` would produce from a real Kafka message, and confirms it reaches
`finalize`. MCP and the model provider are faked; hybrid retrieval runs for real
against the local policy corpus - no live `.NET` stack, Kafka, Redis, or Anthropic
key is needed to run the test suite.

## Evals

```bash
poetry run python -m evals.run_eval   # report only
poetry run python -m evals.gate       # report + pass/fail gate, exits 1 on regression
```

25 cases, real graph, real model provider, real retrieval. The gate also runs in CI. See
[`evals/README.md`](evals/README.md) for what's measured and how the gate's
thresholds are chosen.
