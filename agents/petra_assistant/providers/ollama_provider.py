"""Ollama-backed ModelProvider: a free, fully local second provider.

Brought forward from Phase 2's multi-provider design for budget reasons - no
API key, no per-token cost - but it's the same ModelProvider protocol
AnthropicProvider implements, so the rest of the graph doesn't know or care
which one is actually running.

Ollama has no forced-tool-use equivalent, so structured output here uses its
own JSON-schema-constrained decoding (the `format` field on /api/chat,
passed the Pydantic schema's JSON schema) and validates the result against
the schema, retrying once on a malformed response - a local 7-8B model is
less reliable at this than a frontier hosted model, so unlike
AnthropicProvider this one doesn't just trust the first response.
"""

from __future__ import annotations

import os

import httpx
from pydantic import ValidationError

from petra_assistant.providers.base import SchemaT

_DEFAULT_MODEL = os.environ.get("OLLAMA_MODEL", "llama3.1:8b")
_BASE_URL = os.environ.get("OLLAMA_BASE_URL", "http://localhost:11434")


class OllamaProvider:
    name = "ollama"

    def __init__(self, model: str | None = None, base_url: str | None = None) -> None:
        self._model = model or _DEFAULT_MODEL
        self._client = httpx.AsyncClient(base_url=base_url or _BASE_URL, timeout=120.0)

    async def complete_structured(
        self,
        *,
        system: str,
        user: str,
        schema: type[SchemaT],
        tier: str,
    ) -> SchemaT:
        del tier  # One local model handles every tier for now.

        last_error: Exception | None = None
        for _ in range(2):
            response = await self._client.post(
                "/api/chat",
                json={
                    "model": self._model,
                    "messages": [
                        {"role": "system", "content": system},
                        {"role": "user", "content": user},
                    ],
                    "format": schema.model_json_schema(),
                    "stream": False,
                },
            )
            response.raise_for_status()
            content = response.json()["message"]["content"]
            try:
                return schema.model_validate_json(content)
            except ValidationError as exc:
                last_error = exc

        raise RuntimeError(f"Ollama returned invalid {schema.__name__} JSON twice in a row") from last_error
