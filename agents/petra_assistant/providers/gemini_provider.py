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

import asyncio
import os

from google import genai
from google.genai import errors as genai_errors
from pydantic import ValidationError

from petra_assistant.providers.base import SchemaT
from petra_assistant.telemetry.otel import get_tracer

_DEFAULT_MODEL = os.environ.get("GEMINI_MODEL", "gemini-3.5-flash-lite")
_MAX_JSON_RETRIES = 2
_MAX_RATE_LIMIT_RETRIES = 3
_DEFAULT_RATE_LIMIT_BACKOFF_SECONDS = 20.0
# Same env var fallback_provider.py's PETRA_PROVIDER_TIMEOUT_SECONDS already
# uses, for one shared "how long is a model call allowed to take" knob.
# genai.Client() has no timeout of its own (confirmed by tracing through
# google.genai._api_client - an unset HttpOptions.timeout reaches the
# underlying httpx/aiohttp client as timeout=None), so a truly hung call
# (no response, no error) would otherwise wait forever with nothing to
# retry and nothing to print.
_CALL_TIMEOUT_SECONDS = float(os.environ.get("PETRA_PROVIDER_TIMEOUT_SECONDS", "60"))
# Google's RetryInfo.retryDelay on a 429 can legitimately be enormous under a
# genuinely exhausted quota (observed live: ~5798s, i.e. ~96 minutes) - with
# 3 retries that's nearly 5 hours for one call before even giving up.
# Retrying sooner than suggested won't make a truly exhausted quota succeed,
# but failing fast and loud within a few minutes is far more useful for a CI
# gate than silently (even if now visibly) sleeping out a multi-hour delay -
# the recovery story either way is "re-run once the provider recovers", per
# design.md's accepted rate-limiting risk.
_MAX_RETRY_BACKOFF_SECONDS = 30.0


def _retry_delay_seconds(exc: genai_errors.APIError) -> float:
    error = (exc.details or {}).get("error", {})
    for item in error.get("details", []):
        delay = item.get("retryDelay")
        if delay:
            try:
                return float(delay.rstrip("s"))
            except ValueError:
                pass
    return _DEFAULT_RATE_LIMIT_BACKOFF_SECONDS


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
            json_attempts = 0
            transient_retries = 0

            while json_attempts < _MAX_JSON_RETRIES:
                try:
                    response = await asyncio.wait_for(
                        self._client.aio.models.generate_content(
                            model=self._model,
                            contents=f"{system}\n\n{user}",
                            config={
                                "response_mime_type": "application/json",
                                "response_json_schema": schema.model_json_schema(),
                            },
                        ),
                        timeout=_CALL_TIMEOUT_SECONDS,
                    )
                except (genai_errors.APIError, TimeoutError) as exc:
                    is_timeout = isinstance(exc, TimeoutError)
                    retryable = is_timeout or exc.code in (429, 500, 503)
                    if retryable and transient_retries < _MAX_RATE_LIMIT_RETRIES:
                        transient_retries += 1
                        if is_timeout:
                            delay = _DEFAULT_RATE_LIMIT_BACKOFF_SECONDS
                            reason = f"no response within {_CALL_TIMEOUT_SECONDS:.0f}s"
                        else:
                            suggested_delay = _retry_delay_seconds(exc)
                            delay = min(suggested_delay, _MAX_RETRY_BACKOFF_SECONDS)
                            reason = f"{exc.code} from Gemini"
                            if suggested_delay > delay:
                                reason += (
                                    f" (Gemini suggested {suggested_delay:.0f}s, "
                                    f"capped to {delay:.0f}s)"
                                )
                        # Also a plain print, not just a span event: a CI log has
                        # no Jaeger to read spans from, and asyncio.sleep below
                        # produces zero stdout on its own - without this, a hung
                        # call or a long suggested retryDelay looks identical to
                        # a genuine hang.
                        print(
                            f"[gemini_provider] {reason}, retry "
                            f"{transient_retries}/{_MAX_RATE_LIMIT_RETRIES} after {delay:.0f}s",
                            flush=True,
                        )
                        span.add_event(f"{reason}, retry {transient_retries} after {delay:.0f}s")
                        await asyncio.sleep(delay)
                        continue
                    span.record_exception(exc)
                    raise

                json_attempts += 1
                usage = response.usage_metadata
                if usage is not None:
                    input_tokens += getattr(usage, "prompt_token_count", 0) or 0
                    output_tokens += getattr(usage, "candidates_token_count", 0) or 0
                try:
                    result = schema.model_validate_json(response.text)
                except ValidationError as exc:
                    last_error = exc
                    span.add_event(f"attempt {json_attempts}: invalid {schema.__name__} JSON")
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
