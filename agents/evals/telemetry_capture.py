"""Captures OpenTelemetry spans in memory for one eval case.

Reuses the same gen_ai.* spans the agent already emits in production
(telemetry/otel.py, the providers' "chat {model}" spans) as the eval
harness's source for latency and token usage, instead of writing a second,
separate timer/counter just for evals. A SimpleSpanProcessor exports each
span synchronously on span end (no batching delay), so spans are available
as soon as the graph call that produced them returns.

Registering a TracerProvider here claims the process-wide OpenTelemetry
tracer provider for this run. Safe because run_eval.py/gate.py are standalone
scripts that never import api/main.py (the only other place that configures
one), so nothing else in the process has already claimed it.

Usage: call clear() before running a case, run it, then
spans_from_this_case() to read back what it produced.
"""

from __future__ import annotations

from opentelemetry import trace
from opentelemetry.sdk.resources import Resource
from opentelemetry.sdk.trace import TracerProvider
from opentelemetry.sdk.trace.export import SimpleSpanProcessor
from opentelemetry.sdk.trace.export.in_memory_span_exporter import InMemorySpanExporter

_exporter = InMemorySpanExporter()
_provider = TracerProvider(resource=Resource.create({"service.name": "petra-assistant-eval"}))
_provider.add_span_processor(SimpleSpanProcessor(_exporter))
trace.set_tracer_provider(_provider)


def clear() -> None:
    _exporter.clear()


def spans_from_this_case() -> tuple:
    return _exporter.get_finished_spans()
