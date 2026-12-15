"""OpenTelemetry setup for the agent: a span per graph node, per MCP tool
call, and per model call, using the GenAI semantic conventions
(gen_ai.system, gen_ai.request.model, gen_ai.usage.*). Exported over
OTLP/HTTP to the local Jaeger container (docker compose service `jaeger`,
UI at localhost:16686) so spans are actually visible, not just produced
with nowhere to go.

All five .NET services now also export OTLP/HTTP traces to the same Jaeger
container (Petra.Infrastructure's OtelSetup.AddPetraTelemetry), and the
outbox -> Kafka header -> consumer chain propagates a real W3C traceparent
across process boundaries. kafka_resume.py extracts that header from the
exception.resolved event and links its agent.resume span to the approval
decision's trace instead of rooting a fresh one.
"""

from __future__ import annotations

import functools
import os
from collections.abc import Awaitable, Callable
from typing import Any, TypeVar

from langgraph.errors import GraphInterrupt
from opentelemetry import trace
from opentelemetry.exporter.otlp.proto.http.trace_exporter import OTLPSpanExporter
from opentelemetry.sdk.resources import Resource
from opentelemetry.sdk.trace import TracerProvider
from opentelemetry.sdk.trace.export import BatchSpanProcessor
from opentelemetry.trace import Status, StatusCode

_SERVICE_NAME = "petra-assistant"
_initialized = False


def setup_telemetry() -> None:
    global _initialized
    if _initialized:
        return

    endpoint = os.environ.get("OTEL_EXPORTER_OTLP_ENDPOINT", "http://localhost:4318/v1/traces")
    provider = TracerProvider(resource=Resource.create({"service.name": _SERVICE_NAME}))
    provider.add_span_processor(BatchSpanProcessor(OTLPSpanExporter(endpoint=endpoint)))
    trace.set_tracer_provider(provider)
    _initialized = True


def get_tracer() -> trace.Tracer:
    return trace.get_tracer(_SERVICE_NAME)


F = TypeVar("F", bound=Callable[..., Awaitable[Any]])


def traced_node(name: str) -> Callable[[F], F]:
    """Wraps a LangGraph node coroutine in a span named graph.node.{name}.

    A node that calls interrupt() with no resume value yet raises
    GraphInterrupt to signal the pause to LangGraph's own runtime - that is
    expected control flow, not a failure, so it is recorded as an event on
    the span (status stays OK) rather than as an error, before re-raising
    so the pause still reaches LangGraph normally.
    """

    def decorator(fn: F) -> F:
        @functools.wraps(fn)
        async def wrapper(*args: Any, **kwargs: Any) -> Any:
            with get_tracer().start_as_current_span(f"graph.node.{name}") as span:
                try:
                    return await fn(*args, **kwargs)
                except GraphInterrupt:
                    span.add_event("paused: awaiting human decision")
                    span.set_status(Status(StatusCode.OK))
                    raise
                except Exception as exc:
                    span.record_exception(exc)
                    span.set_status(Status(StatusCode.ERROR, str(exc)))
                    raise

        return wrapper  # type: ignore[return-value]

    return decorator
