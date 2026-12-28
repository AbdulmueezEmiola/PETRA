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

from azure.monitor.opentelemetry.exporter import AzureMonitorTraceExporter
from opentelemetry import trace
from opentelemetry.exporter.otlp.proto.http.trace_exporter import OTLPSpanExporter
from opentelemetry.sdk.resources import Resource
from opentelemetry.sdk.trace import TracerProvider
from opentelemetry.sdk.trace.export import BatchSpanProcessor, SpanExporter

_SERVICE_NAME = "petra-compliance-reviewer"
_LOCAL_OTLP_ENDPOINT = "http://localhost:4318/v1/traces"
_initialized = False


def _span_exporters() -> list[SpanExporter]:
    """Same rules as the .NET services' OtelSetup: Application Insights when
    its connection string is set, OTLP when an endpoint is set, both when both
    are, and the local Jaeger when neither is. Every span is kept."""
    app_insights = os.environ.get("APPLICATIONINSIGHTS_CONNECTION_STRING")
    otlp_endpoint = os.environ.get("OTEL_EXPORTER_OTLP_ENDPOINT")

    exporters: list[SpanExporter] = []
    if app_insights:
        exporters.append(AzureMonitorTraceExporter(connection_string=app_insights))
    if otlp_endpoint or not app_insights:
        exporters.append(OTLPSpanExporter(endpoint=otlp_endpoint or _LOCAL_OTLP_ENDPOINT))
    return exporters


def setup_telemetry() -> None:
    global _initialized
    if _initialized:
        return

    provider = TracerProvider(resource=Resource.create({"service.name": _SERVICE_NAME}))
    for exporter in _span_exporters():
        provider.add_span_processor(BatchSpanProcessor(exporter))
    trace.set_tracer_provider(provider)
    _initialized = True
