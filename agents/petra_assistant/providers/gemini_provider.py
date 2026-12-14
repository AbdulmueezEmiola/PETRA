"""Gemini-backed ModelProvider: a free, hosted second comparison point.

Added to measure a real hosted-model latency number against the local Ollama
provider (see the Jaeger trace comparison this was built for) without
spending anything - Google's AI Studio free tier needs only a GEMINI_API_KEY,
no billing account.

Like Ollama and unlike Anthropic, this is a free/unproven-reliability tier,
so it keeps the same validate-and-retry-once pattern Ollama uses rather than
trusting the first response the way AnthropicProvider does.

Two things below are inferred, not confirmed against a live call, because
the public docs didn't show a worked example of them at the time this was
written: the snake_case attribute names on `response.usage_metadata`
(inferred from the SDK's consistent camelCase-proto -> snake_case-Python
mapping seen elsewhere, e.g. safetyRatings -> safety_ratings) are read with
getattr(..., default=0) so a wrong guess degrades to a missing span
attribute instead of a crash. Confirm the real names next time this runs
live and simplify away the getattr calls once confirmed.
"""

from __future__ import annotations

import os

from google import genai
from pydantic import ValidationError

from petra_assistant.providers.base import SchemaT
from petra_assistant.telemetry.otel import get_tracer

_DEFAULT_MODEL = os.environ.get("GEMINI_MODEL", "gemini-3.5-flash-lite")


class GeminiProvider:
    name = "gemini"

    def __init__(self, model: str | None = None, client: genai.Client | None = None) -> None:
        self._model = model or _DEFAULT_MODEL
        self._client = client or genai.Client()

    async def complete_structured(
        self,
        *,
        system: str,
        user: str,
        schema: type[SchemaT],
        tier: str,
    ) -> SchemaT:
        del tier  # One model handles every tier for now, same as Ollama.

        with get_tracer().start_as_current_span(
            f"chat {self._model}",
            attributes={"gen_ai.system": "gemini", "gen_ai.request.model": self._model},
        ) as span:
            last_error: Exception | None = None
            input_tokens = 0
            output_tokens = 0
            for attempt in range(2):
                response = await self._client.aio.models.generate_content(
                    model=self._model,
                    contents=f"{system}\n\n{user}",
                    config={
                        "response_mime_type": "application/json",
                        "response_json_schema": schema.model_json_schema(),
                    },
                )
                usage = response.usage_metadata
                if usage is not None:
                    input_tokens += getattr(usage, "prompt_token_count", 0) or 0
                    output_tokens += getattr(usage, "candidates_token_count", 0) or 0
                try:
                    result = schema.model_validate_json(response.text)
                except ValidationError as exc:
                    last_error = exc
                    span.add_event(f"attempt {attempt + 1}: invalid {schema.__name__} JSON")
                    continue

                span.set_attribute("gen_ai.response.model", self._model)
                span.set_attribute("gen_ai.usage.input_tokens", input_tokens)
                span.set_attribute("gen_ai.usage.output_tokens", output_tokens)
                return result

            if last_error is not None:
                span.record_exception(last_error)
            raise RuntimeError(
                f"Gemini returned invalid {schema.__name__} JSON twice in a row"
            ) from last_error
