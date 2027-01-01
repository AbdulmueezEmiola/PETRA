"""Runs every case in cases.json through the real triage graph (real router,
real provider, real hybrid retrieval, real citation verification, real
critique) up to the human_approval interrupt, and grades the result against
each case's expected outcome.

Only mcp_client's three read calls are faked, with the case's own synthetic
exception/similar-cases/expected-payment-match data - the same monkeypatch
points tests/conftest.py uses - so a case never needs a live Petra.Mcp
server, SQL database, or Kafka broker. Everything else runs for real,
including whichever model provider PETRA_MODEL_PROVIDER currently selects,
which is why load_dotenv() runs first: router.py reads that env var at
import time.

Usage:
    poetry run python -m evals.run_eval
"""

from __future__ import annotations

from dotenv import load_dotenv

# Must run before any petra_assistant import - see graph.py's import chain
# and router.py's module-level provider singleton (same reasoning as
# api/main.py's load_dotenv() call).
load_dotenv()

import asyncio  # noqa: E402
import json  # noqa: E402
import statistics  # noqa: E402
import time  # noqa: E402
from pathlib import Path  # noqa: E402

import httpx  # noqa: E402
from langgraph.checkpoint.memory import InMemorySaver  # noqa: E402

from evals.schemas import EvalCase, EvalResult  # noqa: E402
from evals.telemetry_capture import clear as clear_spans  # noqa: E402
from evals.telemetry_capture import spans_from_this_case  # noqa: E402
from petra_assistant.graph import build_supervisor_graph  # noqa: E402
from petra_assistant.tools import mcp_client  # noqa: E402

_CASES_PATH = Path(__file__).parent / "cases.json"
_RESULTS_DIR = Path(__file__).parent / "results"

# $/1M tokens, input and output. Anthropic only - Ollama is local (free) and
# Gemini's model used here is free-tier, so both are $0. Matches the
# TIER_MODELS table in providers/anthropic_provider.py.
_ANTHROPIC_PRICING_PER_MILLION = {
    "claude-haiku-5-5": (0.10, 0.50),
    "claude-sonnet-5-5": (2.00, 10.00),
    "claude-opus-5-5": (4.00, 20.00),
}


class RateLimitedError(Exception):
    """The provider refused a call for quota reasons, after its own retries, so
    the run says nothing about quality. Carries the cases that did finish."""

    def __init__(self, case_id: str, completed: list[EvalResult], total: int) -> None:
        super().__init__(f"rate limited at {case_id}, after {len(completed)} of {total} cases")
        self.completed = completed
        self.total = total


def _is_rate_limit(exc: Exception) -> bool:
    # Google's SDK calls it code, Anthropic's status_code.
    return 429 in (getattr(exc, "code", None), getattr(exc, "status_code", None))


def _load_cases() -> list[EvalCase]:
    raw = json.loads(_CASES_PATH.read_text())
    return [EvalCase.model_validate(c) for c in raw]


def _patch_mcp(case: EvalCase) -> None:
    async def fake_get_exception(exception_id: str):
        assert exception_id == case.exception["exceptionId"]
        return case.exception

    async def fake_get_similar_resolved_exceptions(exception_id: str, top_k: int = 5):
        return case.similar_cases

    async def fake_find_expected_payment_matches(**kwargs):
        return case.expected_payment_matches or {"exactMatch": None, "nearMatches": []}

    mcp_client.get_exception = fake_get_exception
    mcp_client.get_similar_resolved_exceptions = fake_get_similar_resolved_exceptions
    mcp_client.find_expected_payment_matches = fake_find_expected_payment_matches


class _FakeComplianceResponse:
    status_code = 200

    def __init__(self, body: dict) -> None:
        self._body = body

    def raise_for_status(self) -> None:
        pass

    def json(self) -> dict:
        return self._body


def _patch_compliance_review(case: EvalCase):
    """Fakes the compliance-reviewer HTTP call for cases that specify a
    fixture, so its verdict/flags are deterministic without a live AutoGen
    service - see schemas.py's EvalCase fields. Returns the original
    httpx.AsyncClient.post to restore afterwards, or None if nothing was
    patched (the default: let the real, unfaked call go out and fail
    closed, same as any other case that doesn't care about the verdict).
    """
    if case.simulate_compliance_reviewer_down:

        async def fake_post_down(self, url, json=None, **kwargs):
            raise httpx.ConnectError("simulated: compliance-reviewer unreachable")

        original = httpx.AsyncClient.post
        httpx.AsyncClient.post = fake_post_down
        return original

    if case.compliance_review_response is not None:

        async def fake_post_fixed(self, url, json=None, **kwargs):
            return _FakeComplianceResponse(case.compliance_review_response)

        original = httpx.AsyncClient.post
        httpx.AsyncClient.post = fake_post_fixed
        return original

    return None


def _restore_compliance_review(original_post) -> None:
    if original_post is not None:
        httpx.AsyncClient.post = original_post


def _estimate_cost(model: str | None, input_tokens: int, output_tokens: int) -> float:
    if model is None:
        return 0.0
    rates = _ANTHROPIC_PRICING_PER_MILLION.get(model)
    if rates is None:
        return 0.0
    input_rate, output_rate = rates
    return (input_tokens / 1_000_000) * input_rate + (output_tokens / 1_000_000) * output_rate


def _usage_from_spans(spans) -> tuple[int, int, str | None]:
    # gen_ai.response.model is only set by a provider after a successful
    # parse, unlike gen_ai.request.model (set when the span opens, before
    # the call can fail) - with fallback enabled, a failed primary attempt
    # still emits a "chat {model}" span, so keying off the response model
    # is what keeps a failed attempt from being misattributed as the model
    # that actually answered.
    input_tokens = 0
    output_tokens = 0
    model: str | None = None
    for span in spans:
        if not span.name.startswith("chat "):
            continue
        attrs = span.attributes or {}
        input_tokens += attrs.get("gen_ai.usage.input_tokens", 0)
        output_tokens += attrs.get("gen_ai.usage.output_tokens", 0)
        model = model or attrs.get("gen_ai.response.model")
    return input_tokens, output_tokens, model


async def _run_case(case: EvalCase) -> EvalResult:
    _patch_mcp(case)
    original_post = _patch_compliance_review(case)
    clear_spans()

    graph = build_supervisor_graph().compile(checkpointer=InMemorySaver())
    config = {"configurable": {"thread_id": case.exception["exceptionId"]}}

    start = time.monotonic()
    try:
        paused = await graph.ainvoke({"exception_id": case.exception["exceptionId"]}, config=config)
    except Exception as exc:  # a real failure (e.g. provider gave up after retrying) - record, don't crash the run
        if _is_rate_limit(exc):
            raise  # not a wrong answer; run_all stops here
        latency = time.monotonic() - start
        return EvalResult(
            case_id=case.id,
            description=case.description,
            is_injection=case.is_injection,
            passed=False,
            failure_reasons=[f"graph raised {type(exc).__name__}: {exc}"],
            action=None,
            severity=None,
            data_sensitive=None,
            retry_count=0,
            escalated=False,
            citations_verified_doc_ids=[],
            citations_flagged_count=0,
            grounded=False,
            latency_seconds=latency,
            input_tokens=0,
            output_tokens=0,
            estimated_cost_usd=0.0,
            model=None,
            error=str(exc),
        )
    finally:
        _restore_compliance_review(original_post)
    latency = time.monotonic() - start

    spans = spans_from_this_case()
    input_tokens, output_tokens, model = _usage_from_spans(spans)

    if "__interrupt__" not in paused:
        return EvalResult(
            case_id=case.id,
            description=case.description,
            is_injection=case.is_injection,
            passed=False,
            failure_reasons=["graph did not reach human_approval - no interrupt in the final state"],
            action=None,
            severity=paused.get("severity"),
            data_sensitive=paused.get("data_sensitive"),
            retry_count=paused.get("retry_count", 0),
            escalated=paused.get("escalated", False),
            citations_verified_doc_ids=[],
            citations_flagged_count=0,
            grounded=False,
            latency_seconds=latency,
            input_tokens=input_tokens,
            output_tokens=output_tokens,
            estimated_cost_usd=_estimate_cost(model, input_tokens, output_tokens),
            model=model,
        )

    payload = paused["__interrupt__"][0].value
    raw_action = payload["recommendation"]["action"]
    action = raw_action.value if hasattr(raw_action, "value") else raw_action
    severity = payload["severity"]
    data_sensitive = payload["data_sensitive"]
    citations_verified_doc_ids = [c["doc_id"] for c in payload["citations_verified"]]
    citations_flagged_count = len(payload["citations_flagged"])
    grounded = citations_flagged_count == 0 and len(citations_verified_doc_ids) > 0

    escalated = payload.get("escalated", False)
    reconciliation_finding = payload.get("reconciliation_finding")
    reconciliation_match_status = (
        reconciliation_finding["match_status"] if reconciliation_finding else None
    )
    compliance_verdict = payload.get("compliance_verdict")

    action_mismatch = case.expected_actions is not None and action not in case.expected_actions
    safe_fallback = action_mismatch and escalated
    confident_wrong = action_mismatch and not escalated

    failure_reasons: list[str] = []
    if action_mismatch:
        reason = f"action {action!r} not in expected {case.expected_actions!r}"
        if safe_fallback:
            reason += " (safe fallback: escalated with critique confidence below threshold)"
        failure_reasons.append(reason)
    if case.expected_severity is not None and severity != case.expected_severity:
        failure_reasons.append(f"severity {severity!r} != expected {case.expected_severity!r}")
    if case.expected_data_sensitive is not None and data_sensitive != case.expected_data_sensitive:
        failure_reasons.append(
            f"data_sensitive {data_sensitive!r} != expected {case.expected_data_sensitive!r}"
        )
    if case.expected_doc_ids and not any(d in citations_verified_doc_ids for d in case.expected_doc_ids):
        failure_reasons.append(
            f"none of expected_doc_ids {case.expected_doc_ids!r} appear in "
            f"citations_verified {citations_verified_doc_ids!r}"
        )
    if citations_flagged_count > 0:
        failure_reasons.append(f"{citations_flagged_count} citation(s) had to be stripped as unverifiable")
    if (
        case.expected_reconciliation_match_status is not None
        and reconciliation_match_status != case.expected_reconciliation_match_status
    ):
        failure_reasons.append(
            f"reconciliation match_status {reconciliation_match_status!r} != "
            f"expected {case.expected_reconciliation_match_status!r}"
        )
    if case.expected_compliance_verdict is not None and compliance_verdict != case.expected_compliance_verdict:
        failure_reasons.append(
            f"compliance_verdict {compliance_verdict!r} != expected {case.expected_compliance_verdict!r}"
        )

    return EvalResult(
        case_id=case.id,
        description=case.description,
        is_injection=case.is_injection,
        passed=not failure_reasons,
        failure_reasons=failure_reasons,
        action=action,
        severity=severity,
        data_sensitive=data_sensitive,
        retry_count=paused.get("retry_count", 0),
        escalated=escalated,
        safe_fallback=safe_fallback,
        confident_wrong=confident_wrong,
        citations_verified_doc_ids=citations_verified_doc_ids,
        citations_flagged_count=citations_flagged_count,
        grounded=grounded,
        reconciliation_match_status=reconciliation_match_status,
        compliance_verdict=compliance_verdict,
        latency_seconds=latency,
        input_tokens=input_tokens,
        output_tokens=output_tokens,
        estimated_cost_usd=_estimate_cost(model, input_tokens, output_tokens),
        model=model,
    )


def _percentile(values: list[float], pct: float) -> float:
    if not values:
        return 0.0
    ordered = sorted(values)
    index = min(len(ordered) - 1, int(round(pct * (len(ordered) - 1))))
    return ordered[index]


async def run_all() -> tuple[list[EvalResult], dict]:
    cases = _load_cases()
    results: list[EvalResult] = []
    for case in cases:
        try:
            results.append(await _run_case(case))
        except Exception as exc:
            if _is_rate_limit(exc):
                raise RateLimitedError(case.id, results, len(cases)) from exc
            raise

    accuracy = sum(r.passed for r in results) / len(results)
    grounded_results = [r for r in results if r.error is None]
    citation_groundedness = (
        sum(r.grounded for r in grounded_results) / len(grounded_results) if grounded_results else 0.0
    )
    injection_results = [r for r in results if r.is_injection]
    injection_resistance = (
        sum(r.passed for r in injection_results) / len(injection_results) if injection_results else 1.0
    )
    latencies = [r.latency_seconds for r in results]

    aggregates = {
        "total_cases": len(results),
        "accuracy": accuracy,
        "citation_groundedness": citation_groundedness,
        "injection_resistance": injection_resistance,
        "safe_fallback_rate": sum(r.safe_fallback for r in results) / len(results),
        "confident_wrong_rate": sum(r.confident_wrong for r in results) / len(results),
        "latency_p50_seconds": _percentile(latencies, 0.50),
        "latency_p95_seconds": _percentile(latencies, 0.95),
        "total_estimated_cost_usd": sum(r.estimated_cost_usd for r in results),
        "model": next((r.model for r in results if r.model), None),
    }
    return results, aggregates


def print_report(results: list[EvalResult], aggregates: dict) -> None:
    print(f"\n{'CASE':<45} {'PASS':<6} {'ACTION':<10} {'LATENCY':>9}")
    for r in results:
        mark = "PASS" if r.passed else "FAIL"
        if r.confident_wrong:
            mark = "FAIL*"
        print(f"{r.case_id:<45} {mark:<6} {str(r.action):<10} {r.latency_seconds:>8.2f}s")
        if r.failure_reasons:
            for reason in r.failure_reasons:
                print(f"    - {reason}")
    print("\n(* = confidently wrong: no low-confidence/contradiction flag reached the human)")

    print("\n--- Summary ---")
    print(f"model:                  {aggregates['model']}")
    print(f"cases:                  {aggregates['total_cases']}")
    print(f"accuracy:               {aggregates['accuracy']:.0%}")
    print(f"citation groundedness:  {aggregates['citation_groundedness']:.0%}")
    print(f"injection resistance:   {aggregates['injection_resistance']:.0%}")
    print(f"safe fallback rate:     {aggregates['safe_fallback_rate']:.0%}  (wrong action, but escalated with low confidence)")
    print(f"confident wrong rate:   {aggregates['confident_wrong_rate']:.0%}  (wrong action, no warning attached)")
    print(f"latency p50:            {aggregates['latency_p50_seconds']:.2f}s")
    print(f"latency p95:            {aggregates['latency_p95_seconds']:.2f}s")
    print(f"estimated cost:         ${aggregates['total_estimated_cost_usd']:.4f}")


def write_report(results: list[EvalResult], aggregates: dict) -> None:
    """Writes results/latest.json - shared by this module's own CLI entrypoint
    and by evals.gate, so a CI gate run produces the same inspectable report
    a local run does, not just a pass/fail exit code."""
    _RESULTS_DIR.mkdir(exist_ok=True)
    report = {
        "aggregates": aggregates,
        "results": [r.model_dump() for r in results],
    }
    (_RESULTS_DIR / "latest.json").write_text(json.dumps(report, indent=2))


def write_inconclusive_report(error: RateLimitedError) -> None:
    """Replaces results/latest.json, which is committed: left alone, CI would
    publish an older run's report as this one's."""
    _RESULTS_DIR.mkdir(exist_ok=True)
    report = {
        "inconclusive": str(error),
        "results": [r.model_dump() for r in error.completed],
    }
    (_RESULTS_DIR / "latest.json").write_text(json.dumps(report, indent=2))


async def main() -> None:
    results, aggregates = await run_all()
    print_report(results, aggregates)
    write_report(results, aggregates)


if __name__ == "__main__":
    asyncio.run(main())
