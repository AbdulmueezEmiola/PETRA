"""Isolated test of FallbackProvider's own logic - two trivial fake
providers, no network, no real model. Confirms it falls back exactly once
on a primary failure, returns the primary's result untouched when the
primary succeeds, and raises a combined error naming both providers when
both fail.
"""

from __future__ import annotations

import pytest

from petra_assistant.providers.fallback_provider import FallbackProvider
from petra_assistant.tools.schemas import Action, Citation, Recommendation

_RECOMMENDATION = Recommendation(
    action=Action.ESCALATE,
    rationale="test",
    citations=[Citation(doc_id="POL-IBAN", chunk_id="POL-IBAN:0", quote="test")],
    confidence=0.8,
)


class _FakeProvider:
    def __init__(self, name: str, *, fails: bool = False) -> None:
        self.name = name
        self._fails = fails
        self.calls = 0

    async def complete_structured(self, *, system, user, schema, tier):
        self.calls += 1
        if self._fails:
            raise RuntimeError(f"{self.name} is down")
        return _RECOMMENDATION


async def _complete(provider: FallbackProvider) -> Recommendation:
    return await provider.complete_structured(
        system="s", user="u", schema=Recommendation, tier="standard"
    )


async def test_primary_success_never_touches_secondary():
    primary = _FakeProvider("primary")
    secondary = _FakeProvider("secondary")
    provider = FallbackProvider(primary, secondary)

    result = await _complete(provider)

    assert result == _RECOMMENDATION
    assert primary.calls == 1
    assert secondary.calls == 0


async def test_primary_failure_falls_back_to_secondary():
    primary = _FakeProvider("primary", fails=True)
    secondary = _FakeProvider("secondary")
    provider = FallbackProvider(primary, secondary)

    result = await _complete(provider)

    assert result == _RECOMMENDATION
    assert primary.calls == 1
    assert secondary.calls == 1


async def test_both_failing_raises_combined_error_naming_both():
    primary = _FakeProvider("primary", fails=True)
    secondary = _FakeProvider("secondary", fails=True)
    provider = FallbackProvider(primary, secondary)

    with pytest.raises(RuntimeError, match="primary.*secondary"):
        await _complete(provider)
