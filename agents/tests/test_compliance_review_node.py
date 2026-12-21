"""Unit tests for the supervisor's compliance_review node: fail-closed on
timeout/error/non-2xx, and a normal pass-through of a real response.
"""

from __future__ import annotations

import httpx
import pytest

from petra_assistant.nodes.compliance_review import compliance_review

_STATE = {
    "exception_id": "exc-1",
    "exception": {
        "ruleCode": "IBAN_CHECKSUM",
        "payment": {
            "endToEndId": "INV-1001",
            "debtorIban": "GB29NWBK60161331926819",
            "creditorIban": "DE89370400440532013000",
            "amount": 1000.0,
            "currency": "EUR",
        },
    },
    "recommendation": {"action": "release", "rationale": "fine", "confidence": 0.9},
}


class _FakeResponse:
    def __init__(self, json_body: dict, status_code: int = 200):
        self._json_body = json_body
        self.status_code = status_code

    def raise_for_status(self):
        if self.status_code >= 400:
            request = httpx.Request("POST", "http://fake")
            raise httpx.HTTPStatusError("error", request=request, response=httpx.Response(self.status_code, request=request))

    def json(self):
        return self._json_body


async def test_timeout_escalates_rather_than_erroring(monkeypatch):
    async def fake_post(self, url, json=None, **kwargs):
        raise httpx.ConnectTimeout("timed out")

    monkeypatch.setattr(httpx.AsyncClient, "post", fake_post)

    result = await compliance_review(_STATE)

    assert result["compliance_verdict"] == "block"
    assert any(f["code"] == "COMPLIANCE_REVIEWER_UNAVAILABLE" for f in result["compliance_flags"])


async def test_connection_error_escalates_rather_than_erroring(monkeypatch):
    async def fake_post(self, url, json=None, **kwargs):
        raise httpx.ConnectError("connection refused")

    monkeypatch.setattr(httpx.AsyncClient, "post", fake_post)

    result = await compliance_review(_STATE)

    assert result["compliance_verdict"] == "block"


async def test_non_2xx_escalates_rather_than_erroring(monkeypatch):
    async def fake_post(self, url, json=None, **kwargs):
        return _FakeResponse({}, status_code=500)

    monkeypatch.setattr(httpx.AsyncClient, "post", fake_post)

    result = await compliance_review(_STATE)

    assert result["compliance_verdict"] == "block"


async def test_successful_response_passes_through_verdict_and_flags(monkeypatch):
    async def fake_post(self, url, json=None, **kwargs):
        assert json["rule_code"] == "IBAN_CHECKSUM"
        assert json["approval_pending"] is True
        return _FakeResponse({"verdict": "flags", "flags": [{"code": "X", "detail": "y"}]})

    monkeypatch.setattr(httpx.AsyncClient, "post", fake_post)

    result = await compliance_review(_STATE)

    assert result["compliance_verdict"] == "flags"
    assert result["compliance_flags"] == [{"code": "X", "detail": "y"}]
