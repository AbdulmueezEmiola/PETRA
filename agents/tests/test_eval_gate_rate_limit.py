"""Running out of model quota is reported as such, not as a quality regression."""

from __future__ import annotations

import json

import pytest
from google.genai import errors as genai_errors

from evals import gate, run_eval


class _FailingGraph:
    """Finishes `succeed` cases (without an interrupt), then the provider fails."""

    def __init__(self, succeed: int, code: int):
        self.calls = 0
        self._succeed = succeed
        self._code = code

    def compile(self, **kwargs):
        return self

    async def ainvoke(self, *args, **kwargs):
        self.calls += 1
        if self.calls > self._succeed:
            raise genai_errors.APIError(self._code, {"error": {"message": "no"}})
        return {}


@pytest.fixture
def run_gate(monkeypatch, tmp_path):
    # _run_case assigns these directly; registering them here restores them.
    for name in ("get_exception", "get_similar_resolved_exceptions", "find_expected_payment_matches"):
        monkeypatch.setattr(run_eval.mcp_client, name, getattr(run_eval.mcp_client, name))
    monkeypatch.setattr(run_eval, "_RESULTS_DIR", tmp_path)

    async def run(graph):
        monkeypatch.setattr(run_eval, "build_supervisor_graph", lambda: graph)
        return await gate.main(), json.loads((tmp_path / "latest.json").read_text())

    return run


async def test_rate_limit_stops_the_run_as_inconclusive(run_gate, capsys):
    graph = _FailingGraph(succeed=2, code=429)

    exit_code, report = await run_gate(graph)

    assert exit_code == 2
    assert graph.calls == 3
    assert len(report["results"]) == 2
    assert "inconclusive" in report
    output = capsys.readouterr().out
    assert "GATE INCONCLUSIVE" in output
    assert "GATE FAILED" not in output


async def test_any_other_provider_error_still_counts_against_quality(run_gate, capsys):
    graph = _FailingGraph(succeed=0, code=400)

    exit_code, report = await run_gate(graph)

    assert exit_code == 1
    assert graph.calls == len(report["results"]) == report["aggregates"]["total_cases"]
    assert "GATE FAILED" in capsys.readouterr().out
