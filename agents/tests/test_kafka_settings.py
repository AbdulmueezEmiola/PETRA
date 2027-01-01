"""The resume consumer's Kafka connection settings, read from KAFKA_* variables."""

from __future__ import annotations

import pytest

from petra_assistant.api import kafka_resume

_SECURITY_VARS = (
    "KAFKA_SECURITY_PROTOCOL",
    "KAFKA_SASL_MECHANISM",
    "KAFKA_SASL_USERNAME",
    "KAFKA_SASL_PASSWORD",
)


@pytest.mark.parametrize("value", [None, ""])
def test_no_security_settings_gives_a_plain_connection(monkeypatch, value):
    monkeypatch.delenv("KAFKA_BOOTSTRAP_SERVERS", raising=False)
    for name in _SECURITY_VARS:
        if value is None:
            monkeypatch.delenv(name, raising=False)
        else:
            monkeypatch.setenv(name, value)

    assert kafka_resume._consumer_config() == {
        "bootstrap.servers": "localhost:9092",
        "group.id": "petra-triage-agent",
        "auto.offset.reset": "earliest",
        "enable.auto.commit": True,
    }


def test_security_settings_are_applied(monkeypatch):
    monkeypatch.setenv("KAFKA_BOOTSTRAP_SERVERS", "example.servicebus.windows.net:9093")
    monkeypatch.setenv("KAFKA_SECURITY_PROTOCOL", "SASL_SSL")
    monkeypatch.setenv("KAFKA_SASL_MECHANISM", "PLAIN")
    monkeypatch.setenv("KAFKA_SASL_USERNAME", "$ConnectionString")
    monkeypatch.setenv("KAFKA_SASL_PASSWORD", "Endpoint=sb://x/;Key=a=b=")

    config = kafka_resume._consumer_config()

    assert config["bootstrap.servers"] == "example.servicebus.windows.net:9093"
    assert config["security.protocol"] == "SASL_SSL"
    assert config["sasl.mechanism"] == "PLAIN"
    assert config["sasl.username"] == "$ConnectionString"
    assert config["sasl.password"] == "Endpoint=sb://x/;Key=a=b="
    # The real client accepts these names and values (it connects lazily).
    kafka_resume._make_consumer().close()
