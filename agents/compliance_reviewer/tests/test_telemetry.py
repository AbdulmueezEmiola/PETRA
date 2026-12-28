"""Where spans are sent, for each combination of settings."""

from __future__ import annotations

import pytest
from azure.monitor.opentelemetry.exporter import AzureMonitorTraceExporter
from opentelemetry.exporter.otlp.proto.http.trace_exporter import OTLPSpanExporter

from compliance_reviewer.telemetry import _span_exporters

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
