# petra-compliance-reviewer

The compliance-review specialist: a small, self-contained service the
triage supervisor (`agents/petra_assistant`) calls over HTTP after triage
(and reconciliation, when it ran) and before the human-approval gate. Built
in [AutoGen](https://microsoft.github.io/autogen/) rather than LangGraph -
see `openspec/changes/archive/2026-12-21-add-supervisor-specialist-agents/design.md` for why.

No database, MCP, or Kafka client anywhere in this service - everything a
review needs arrives in the request body (`compliance_reviewer/schemas.py`'s
`ReviewRequest`). It can only add flags or force escalation; it never
rewrites the submitted recommendation.

## How it decides

1. `facts.py` computes three facts in plain code, deterministically: is
   either IBAN's country in the flagged-jurisdiction list, is the amount
   over the configured limit, was approval skipped. No model call for this
   part - these have objectively correct answers.
2. If nothing is triggered, the response is an immediate `pass` (no model
   call at all). If approval was skipped, it's an immediate `block`
   (`APPROVAL_SKIPPED`) - also no model call.
3. Otherwise, `conversation.py` runs a two-agent AutoGen `RoundRobinGroupChat`
   (an Analyst that checks whether the recommendation's own rationale
   actually states each triggered concern, and a Critic that reviews the
   Analyst's verdict) to produce the final `pass`/`flags`/`block`.

Fail-closed on timeout/connection error/non-2xx is the **caller's**
responsibility (`petra_assistant/nodes/compliance_review.py`), not this
service's own - a dead service here should never silently become a `pass`.

## Run it

```bash
cd agents/compliance_reviewer

# VIRTUAL_ENV is exported globally in this shell, so poetry commands here
# MUST be prefixed env -u VIRTUAL_ENV, or they silently reuse (and corrupt)
# agents/'s own environment instead of creating this project's own .venv.
env -u VIRTUAL_ENV poetry install
env -u VIRTUAL_ENV poetry run uvicorn compliance_reviewer.api:app --port 8100
```

Needs a model provider for the non-short-circuited path above. Defaults to
Gemini's free tier (hosted) - get a free API key at
[aistudio.google.com/apikey](https://aistudio.google.com/apikey) and set
`COMPLIANCE_REVIEWER_API_KEY` (see `.env.example`). To use local Ollama
instead, install [Ollama](https://ollama.com), `ollama pull llama3.1:8b`,
and set `COMPLIANCE_REVIEWER_BASE_URL=http://localhost:11434/v1` and
`COMPLIANCE_REVIEWER_MODEL=llama3.1:8b` (no key needed).

### Env vars

| Variable | Default | Meaning |
|---|---|---|
| `COMPLIANCE_REVIEWER_MODEL` | `gemini-3.5-flash-lite` | Model name, passed to an OpenAI-compatible endpoint. |
| `COMPLIANCE_REVIEWER_BASE_URL` | `https://generativelanguage.googleapis.com/v1beta/openai/` | Gemini's OpenAI-compatible endpoint by default; point at any OpenAI-API-compatible endpoint (e.g. Ollama's). |
| `COMPLIANCE_REVIEWER_API_KEY` | (none) | Required for the Gemini default - get one at [aistudio.google.com/apikey](https://aistudio.google.com/apikey). Not needed for Ollama. |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | `http://localhost:4318/v1/traces` | Where this service exports its own OTel spans - the same Jaeger container `agents/petra_assistant` uses, so a call from it shows up in the same trace (see `compliance_reviewer/telemetry.py`). |
| `APPLICATIONINSIGHTS_CONNECTION_STRING` | unset | Sends spans to Application Insights. If the OTLP endpoint is also set, they go to both. |

The caller side's env vars (`COMPLIANCE_REVIEWER_URL`,
`COMPLIANCE_REVIEWER_TIMEOUT_SECONDS`) live in `agents/.env` next to the
rest of `petra_assistant`'s config - see `agents/README.md`.

## Test it

```bash
env -u VIRTUAL_ENV poetry run pytest tests/ -q
```

Every test uses `ReplayChatCompletionClient`/a stub model client, or hits
one of the two short-circuit paths - no live Ollama needed to run the suite.
