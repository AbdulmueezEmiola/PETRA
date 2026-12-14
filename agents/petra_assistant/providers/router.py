"""Policy-based routing: classify_severity's output picks a tier, this picks
the provider. One active provider is chosen by the PETRA_MODEL_PROVIDER env
var (default "ollama", since it's free to run); real severity/cost/
sensitivity-driven routing between providers is still open (CLAUDE.md
§9.1) - this only adds automatic fallback on timeout/error from that one
provider to a second, optional one.

Three providers exist: "anthropic" (paid, most reliable structured output),
"ollama" (free, fully local), and "gemini" (free, hosted - added to get a
real hosted-model latency comparison against Ollama without spending
anything; see the Jaeger trace comparison it was built for).

Fallback is opt-in via PETRA_MODEL_FALLBACK_PROVIDER: unset, behavior is
exactly as before (one provider, no wrapping). Set it to a second provider
name and every call tries PETRA_MODEL_PROVIDER first, under a
PETRA_PROVIDER_TIMEOUT_SECONDS wall-clock timeout (default 60s), and falls
back once on any exception or timeout.
"""

from __future__ import annotations

import os

from petra_assistant.providers.base import ModelProvider


def _build_named_provider(name: str) -> ModelProvider:
    if name == "anthropic":
        from petra_assistant.providers.anthropic_provider import AnthropicProvider

        return AnthropicProvider()
    if name == "gemini":
        from petra_assistant.providers.gemini_provider import GeminiProvider

        return GeminiProvider()
    if name == "ollama":
        from petra_assistant.providers.ollama_provider import OllamaProvider

        return OllamaProvider()
    raise ValueError(f"Unknown model provider: {name!r}")


def _build_provider() -> ModelProvider:
    primary_name = os.environ.get("PETRA_MODEL_PROVIDER", "ollama")
    primary = _build_named_provider(primary_name)

    fallback_name = os.environ.get("PETRA_MODEL_FALLBACK_PROVIDER")
    if not fallback_name:
        return primary
    if fallback_name == primary_name:
        raise ValueError(
            "PETRA_MODEL_FALLBACK_PROVIDER must differ from PETRA_MODEL_PROVIDER"
        )

    from petra_assistant.providers.fallback_provider import FallbackProvider

    secondary = _build_named_provider(fallback_name)
    timeout_seconds = float(os.environ.get("PETRA_PROVIDER_TIMEOUT_SECONDS", "60"))
    return FallbackProvider(primary, secondary, timeout_seconds=timeout_seconds)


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
