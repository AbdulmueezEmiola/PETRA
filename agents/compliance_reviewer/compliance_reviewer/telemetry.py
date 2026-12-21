"""OpenTelemetry setup for the compliance-reviewer service, mirroring
petra-assistant's own setup (petra_assistant/telemetry/otel.py) but
simpler: this service has no graph nodes of its own, so it needs only a
TracerProvider and FastAPI auto-instrumentation.

FastAPIInstrumentor extracts the incoming traceparent header the triage
supervisor's compliance_review node injects (see nodes/compliance_review.py)
and uses it as the parent context for the request span it creates, so the
/review call lands as a child of that node's own span in Jaeger - one
connected trace spanning both processes, not two separate ones.
"""

from __future__ import annotations

import os

from opentelemetry import trace
from opentelemetry.exporter.otlp.proto.http.trace_exporter import OTLPSpanExporter
from opentelemetry.sdk.resources import Resource
from opentelemetry.sdk.trace import TracerProvider
from opentelemetry.sdk.trace.export import BatchSpanProcessor

_SERVICE_NAME = "petra-compliance-reviewer"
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
