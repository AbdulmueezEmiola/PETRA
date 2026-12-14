"""Policy-based routing: classify_severity's output picks a tier
(critic/standard/escalated, from severity + data sensitivity - see
pick_tier), this picks which provider handles that tier.

Every tier defaults to PETRA_MODEL_PROVIDER (default "ollama"), so with no
per-tier override set, every call uses the one configured provider - exactly
the prior behavior, and what the eval harness relies on for a clean
provider-vs-provider comparison. Set PETRA_PROVIDER_CRITIC,
PETRA_PROVIDER_STANDARD, and/or PETRA_PROVIDER_ESCALATED to override just
that tier, e.g. PETRA_PROVIDER_ESCALATED=anthropic to reserve the paid,
most-reliable provider for Critical-severity/data-sensitive cases while
everything else stays on the free default.

A payment's amount is a third input a fuller routing policy could weigh
alongside severity and data sensitivity - not wired in here: the agent's
exception payload carries the amount but not the client's actual configured
limit to compare it against (that lives in the .NET side, not plumbed
through MCP), so a code-level amount threshold here would be an invented
number, not a real signal. A named gap, not a silently dropped one.

Three providers exist: "anthropic" (paid, most reliable structured output),
"ollama" (free, fully local), and "gemini" (free, hosted - added to get a
real hosted-model latency comparison against Ollama without spending
anything; see the Jaeger trace comparison it was built for).

Fallback is opt-in via PETRA_MODEL_FALLBACK_PROVIDER: unset, no wrapping.
Set it to a second provider name and every tier's call tries its own
provider first, under a PETRA_PROVIDER_TIMEOUT_SECONDS wall-clock timeout
(default 60s), and falls back once on any exception or timeout.
"""

from __future__ import annotations

import os

from petra_assistant.providers.base import ModelProvider

_TIERS = ("critic", "standard", "escalated")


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


def _provider_name_for_tier(tier: str, default_name: str) -> str:
    return os.environ.get(f"PETRA_PROVIDER_{tier.upper()}") or default_name


def _build_providers() -> dict[str, ModelProvider]:
    default_name = os.environ.get("PETRA_MODEL_PROVIDER", "ollama")
    fallback_name = os.environ.get("PETRA_MODEL_FALLBACK_PROVIDER")
    timeout_seconds = float(os.environ.get("PETRA_PROVIDER_TIMEOUT_SECONDS", "60"))

    instances: dict[str, ModelProvider] = {}

    def instance(name: str) -> ModelProvider:
        if name not in instances:
            instances[name] = _build_named_provider(name)
        return instances[name]

    def wrapped(name: str) -> ModelProvider:
        primary = instance(name)
        if not fallback_name or fallback_name == name:
            return primary

        from petra_assistant.providers.fallback_provider import FallbackProvider

        return FallbackProvider(primary, instance(fallback_name), timeout_seconds=timeout_seconds)

    return {tier: wrapped(_provider_name_for_tier(tier, default_name)) for tier in _TIERS}


_providers = _build_providers()


def pick_tier(*, severity: str, data_sensitive: bool) -> str:
    if data_sensitive or severity == "Critical":
        return "escalated"
    if severity in ("High", "Medium"):
        return "standard"
    return "critic"


def get_provider(tier: str) -> ModelProvider:
    return _providers[tier]
