"""Isolated test of the tier -> provider resolution logic in router.py.
Calls _build_providers() directly with monkeypatched env vars rather than
the module-level _providers (locked in at import time), and sticks to
"anthropic"/"ollama" (both side-effect-free to construct with no API key)
rather than "gemini", which validates its API key at construction.
"""

from __future__ import annotations

from petra_assistant.providers import router


def _clear_tier_env(monkeypatch):
    for var in (
        "PETRA_MODEL_PROVIDER",
        "PETRA_MODEL_FALLBACK_PROVIDER",
        "PETRA_PROVIDER_CRITIC",
        "PETRA_PROVIDER_STANDARD",
        "PETRA_PROVIDER_ESCALATED",
    ):
        monkeypatch.delenv(var, raising=False)


def test_default_all_tiers_use_same_cached_provider(monkeypatch):
    _clear_tier_env(monkeypatch)
    monkeypatch.setenv("PETRA_MODEL_PROVIDER", "ollama")

    providers = router._build_providers()

    assert {p.name for p in providers.values()} == {"ollama"}
    assert providers["critic"] is providers["standard"] is providers["escalated"]


def test_per_tier_override_wins_for_that_tier_only(monkeypatch):
    _clear_tier_env(monkeypatch)
    monkeypatch.setenv("PETRA_MODEL_PROVIDER", "ollama")
    monkeypatch.setenv("PETRA_PROVIDER_ESCALATED", "anthropic")

    providers = router._build_providers()

    assert providers["critic"].name == "ollama"
    assert providers["standard"].name == "ollama"
    assert providers["escalated"].name == "anthropic"
    assert providers["critic"] is providers["standard"]
    assert providers["critic"] is not providers["escalated"]


def test_fallback_wraps_every_tier_with_the_same_secondary(monkeypatch):
    _clear_tier_env(monkeypatch)
    monkeypatch.setenv("PETRA_MODEL_PROVIDER", "ollama")
    monkeypatch.setenv("PETRA_MODEL_FALLBACK_PROVIDER", "anthropic")

    providers = router._build_providers()

    for tier in ("critic", "standard", "escalated"):
        provider = providers[tier]
        assert provider.name == "ollama"
        assert provider._secondary.name == "anthropic"

    # The underlying ollama/anthropic instances are cached and shared across
    # tiers even though each tier gets its own FallbackProvider wrapper.
    assert providers["critic"]._primary is providers["standard"]._primary
    assert providers["critic"]._secondary is providers["standard"]._secondary
