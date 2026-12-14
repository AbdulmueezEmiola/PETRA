from __future__ import annotations

import anthropic
from pydantic import BaseModel

from petra_assistant.providers.base import SchemaT
from petra_assistant.telemetry.otel import get_tracer

# Policy-based routing target: classify_severity picks the tier, the router
# picks the provider, the provider picks the model. Haiku handles the cheap
# critique pass; Sonnet is the default drafting model; Opus is reserved for
# escalated/sensitive cases.
TIER_MODELS = {
    "critic": "claude-haiku-5-5",
    "standard": "claude-sonnet-5-5",
    "escalated": "claude-opus-5-5",
}


class AnthropicProvider:
    name = "anthropic"

    def __init__(self, client: anthropic.AsyncAnthropic | None = None) -> None:
        self._client = client or anthropic.AsyncAnthropic()

    async def complete_structured(
        self,
        *,
        system: str,
        user: str,
        schema: type[SchemaT],
        tier: str,
    ) -> SchemaT:
        model = TIER_MODELS.get(tier, TIER_MODELS["standard"])
        with get_tracer().start_as_current_span(
            f"chat {model}",
            attributes={"gen_ai.system": "anthropic", "gen_ai.request.model": model},
        ) as span:
            response = await self._client.messages.parse(
                model=model,
                max_tokens=4096,
                system=system,
                messages=[{"role": "user", "content": user}],
                output_format=schema,
            )
            span.set_attribute("gen_ai.response.model", response.model)
            span.set_attribute("gen_ai.usage.input_tokens", response.usage.input_tokens)
            span.set_attribute("gen_ai.usage.output_tokens", response.usage.output_tokens)
            parsed = response.parsed_output
            assert isinstance(parsed, BaseModel)
            return parsed  # type: ignore[return-value]
