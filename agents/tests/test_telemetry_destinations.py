"""Where spans are sent, for each combination of settings."""

from __future__ import annotations

import gzip
import json
import threading
from http.server import BaseHTTPRequestHandler, HTTPServer

import pytest
from azure.monitor.opentelemetry.exporter import AzureMonitorTraceExporter
from opentelemetry.exporter.otlp.proto.http.trace_exporter import OTLPSpanExporter
from opentelemetry.sdk.resources import Resource
from opentelemetry.sdk.trace import TracerProvider
from opentelemetry.sdk.trace.export import SimpleSpanProcessor

from petra_assistant.telemetry.otel import _span_exporters

_APP_INSIGHTS = "InstrumentationKey=00000000-0000-0000-0000-000000000001"


@pytest.fixture(autouse=True)
def no_exporter_self_reporting(monkeypatch):
    monkeypatch.setenv("APPLICATIONINSIGHTS_STATSBEAT_DISABLED_ALL", "true")


@pytest.mark.parametrize(
    ("app_insights", "otlp", "expected"),
    [
        (None, None, [OTLPSpanExporter]),
        ("", "", [OTLPSpanExporter]),
        (None, "http://jaeger:4318/v1/traces", [OTLPSpanExporter]),
        (_APP_INSIGHTS, None, [AzureMonitorTraceExporter]),
        (_APP_INSIGHTS, "http://jaeger:4318/v1/traces", [AzureMonitorTraceExporter, OTLPSpanExporter]),
    ],
)
def test_destination_follows_the_settings(monkeypatch, app_insights, otlp, expected):
    for name, value in {
        "APPLICATIONINSIGHTS_CONNECTION_STRING": app_insights,
        "OTEL_EXPORTER_OTLP_ENDPOINT": otlp,
    }.items():
        if value is None:
            monkeypatch.delenv(name, raising=False)
        else:
            monkeypatch.setenv(name, value)

    exporters = _span_exporters()

    assert [type(e) for e in exporters] == expected
    if expected[-1] is OTLPSpanExporter:
        assert exporters[-1]._endpoint == (otlp or "http://localhost:4318/v1/traces")
    for exporter in exporters:
        exporter.shutdown()


def test_model_call_details_reach_application_insights(monkeypatch):
    received = []

    class Collector(BaseHTTPRequestHandler):
        def do_POST(self):
            body = self.rfile.read(int(self.headers["Content-Length"]))
            if self.headers.get("Content-Encoding") == "gzip":
                body = gzip.decompress(body)
            items = [json.loads(line) for line in body.splitlines()] if body[:1] != b"[" else json.loads(body)
            received.extend(items)
            reply = json.dumps({"itemsReceived": len(items), "itemsAccepted": len(items), "errors": []}).encode()
            self.send_response(200)
            self.send_header("Content-Type", "application/json")
            self.send_header("Content-Length", str(len(reply)))
            self.end_headers()
            self.wfile.write(reply)

        def log_message(self, *args):
            pass

    server = HTTPServer(("127.0.0.1", 0), Collector)
    threading.Thread(target=server.serve_forever, daemon=True).start()
    monkeypatch.delenv("OTEL_EXPORTER_OTLP_ENDPOINT", raising=False)
    monkeypatch.setenv(
        "APPLICATIONINSIGHTS_CONNECTION_STRING",
        f"{_APP_INSIGHTS};IngestionEndpoint=http://127.0.0.1:{server.server_port}/",
    )
    provider = TracerProvider(resource=Resource.create({"service.name": "petra-assistant"}))
    for exporter in _span_exporters():
        provider.add_span_processor(SimpleSpanProcessor(exporter))

    # The attributes every model provider sets (see providers/*_provider.py).
    with provider.get_tracer("test").start_as_current_span(
        "chat some-model", attributes={"gen_ai.system": "gemini", "gen_ai.request.model": "some-model"}
    ) as span:
        span.set_attribute("gen_ai.usage.input_tokens", 123)
        span.set_attribute("gen_ai.usage.output_tokens", 45)
    provider.shutdown()
    server.shutdown()

    item = next(i for i in received if i["data"]["baseData"].get("name") == "chat some-model")
    assert item["tags"]["ai.cloud.role"] == "petra-assistant"
    properties = item["data"]["baseData"]["properties"]
    assert properties["gen_ai.request.model"] == "some-model"
    assert properties["gen_ai.usage.input_tokens"] == "123"
    assert properties["gen_ai.usage.output_tokens"] == "45"
