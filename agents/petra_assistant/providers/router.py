"""Policy-based routing: classify_severity's output picks a tier, this picks
the provider. Phase 1 ships one active provider at a time, chosen by the
PETRA_MODEL_PROVIDER env var (default "ollama", since it's free to run);
Phase 2 adds real severity/cost/sensitivity-driven routing between them and
automatic fallback on timeout/error from the primary.

Three providers exist: "anthropic" (paid, most reliable structured output),
"ollama" (free, fully local), and "gemini" (free, hosted - added to get a
real hosted-model latency comparison against Ollama without spending
anything; see the Jaeger trace comparison it was built for).
"""

from __future__ import annotations

import os

from petra_assistant.providers.base import ModelProvider


def _build_provider() -> ModelProvider:
    name = os.environ.get("PETRA_MODEL_PROVIDER", "ollama")
    if name == "anthropic":
        from petra_assistant.providers.anthropic_provider import AnthropicProvider

        return AnthropicProvider()
    if name == "gemini":
        from petra_assistant.providers.gemini_provider import GeminiProvider

        return GeminiProvider()
    from petra_assistant.providers.ollama_provider import OllamaProvider

    return OllamaProvider()


_provider = _build_provider()


def pick_tier(*, severity: str, data_sensitive: bool) -> str:
    if data_sensitive or severity == "Critical":
        return "escalated"
    if severity in ("High", "Medium"):
        return "standard"
    return "critic"


def get_provider(tier: str) -> ModelProvider:
    del tier  # Phase 1: one provider for every tier; Phase 2 will branch here.
    return _provider
