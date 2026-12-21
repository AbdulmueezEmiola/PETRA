"""API-level tests via FastAPI's TestClient, running the real lifespan
(so the real OpenAIChatCompletionClient gets constructed - construction is
lazy, no network call, so this needs no live Ollama). The two fully-
deterministic /review paths are exercised end to end through the real app;
a path that needs an actual model call is covered at the conversation/review
unit-test level instead (test_conversation.py, test_review.py), not here.
"""

from __future__ import annotations

from fastapi.testclient import TestClient

from compliance_reviewer.api import app
from tests.conftest import make_request


def test_health_returns_ok():
    with TestClient(app) as client:
        response = client.get("/health")

    assert response.status_code == 200
    assert response.json() == {"status": "ok"}


def test_review_endpoint_blocks_when_approval_skipped():
    request = make_request(approval_pending=False)

    with TestClient(app) as client:
        response = client.post("/review", json=request.model_dump(mode="json"))

    assert response.status_code == 200
    body = response.json()
    assert body["verdict"] == "block"
    assert any(f["code"] == "APPROVAL_SKIPPED" for f in body["flags"])


def test_review_endpoint_passes_when_nothing_triggered():
    request = make_request()

    with TestClient(app) as client:
        response = client.post("/review", json=request.model_dump(mode="json"))

    assert response.status_code == 200
    assert response.json() == {"verdict": "pass", "flags": []}
