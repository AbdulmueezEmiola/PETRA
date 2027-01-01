"""A model provider's failure reaches the API's caller as something it can act on."""

from __future__ import annotations

import httpx
import pytest
from google.genai import errors as genai_errors

from petra_assistant.api.main import app


class _FailingGraph:
    def __init__(self, code: int):
        self._code = code

    async def ainvoke(self, *args, **kwargs):
        raise genai_errors.APIError(self._code, {"error": {"message": "secret-ish detail"}})


@pytest.mark.parametrize(
    ("provider_code", "status", "detail"),
    [(429, 503, "model_rate_limited"), (400, 502, "model_provider_error")],
)
async def test_provider_error_is_named(provider_code, status, detail):
    app.state.graph = _FailingGraph(provider_code)
    async with httpx.AsyncClient(transport=httpx.ASGITransport(app=app), base_url="http://test") as client:
        response = await client.post("/triage/some-id")

    assert response.status_code == status
    assert response.json() == {"detail": detail}
