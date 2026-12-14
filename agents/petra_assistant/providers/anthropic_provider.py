from __future__ import annotations

import anthropic
from pydantic import BaseModel

from petra_assistant.providers.base import SchemaT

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
        response = await self._client.messages.parse(
            model=model,
            max_tokens=4096,
            system=system,
            messages=[{"role": "user", "content": user}],
            output_format=schema,
        )
        parsed = response.parsed_output
        assert isinstance(parsed, BaseModel)
        return parsed  # type: ignore[return-value]
