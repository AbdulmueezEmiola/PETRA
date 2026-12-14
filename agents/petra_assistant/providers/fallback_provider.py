"""Wraps two ModelProviders so a primary provider's failure or hang doesn't
reach the graph: complete_structured tries the primary under a wall-clock
timeout, and on any exception or timeout, retries once on the secondary
before the call is allowed to fail outright.

Implements the same ModelProvider protocol as every concrete provider, so
this is a router-level wrap only - nodes call router.get_provider() exactly
as before and have no idea whether a fallback is configured.
"""

from __future__ import annotations

import asyncio

from petra_assistant.providers.base import ModelProvider, SchemaT
from petra_assistant.telemetry.otel import get_tracer


class FallbackProvider:
    def __init__(
        self,
        primary: ModelProvider,
        secondary: ModelProvider,
        *,
        timeout_seconds: float = 60.0,
    ) -> None:
        self._primary = primary
        self._secondary = secondary
        self._timeout_seconds = timeout_seconds
        self.name = primary.name

    async def complete_structured(
        self,
        *,
        system: str,
        user: str,
        schema: type[SchemaT],
        tier: str,
    ) -> SchemaT:
        with get_tracer().start_as_current_span(
            "provider_fallback",
            attributes={
                "petra.fallback.primary": self._primary.name,
                "petra.fallback.secondary": self._secondary.name,
            },
        ) as span:
            primary_failure: str | None = None
            try:
                return await asyncio.wait_for(
                    self._primary.complete_structured(
                        system=system, user=user, schema=schema, tier=tier
                    ),
                    timeout=self._timeout_seconds,
                )
            except Exception as primary_exc:
                primary_failure = f"{type(primary_exc).__name__}: {primary_exc}"
                span.add_event(
                    f"primary provider {self._primary.name} failed "
                    f"({primary_failure}), falling back to {self._secondary.name}"
                )
                span.record_exception(primary_exc)

            try:
                return await asyncio.wait_for(
                    self._secondary.complete_structured(
                        system=system, user=user, schema=schema, tier=tier
                    ),
                    timeout=self._timeout_seconds,
                )
            except Exception as secondary_exc:
                span.add_event(
                    f"secondary provider {self._secondary.name} also failed "
                    f"({type(secondary_exc).__name__}: {secondary_exc})"
                )
                span.record_exception(secondary_exc)
                raise RuntimeError(
                    f"Both providers failed: primary {self._primary.name} ({primary_failure}), "
                    f"secondary {self._secondary.name} ({type(secondary_exc).__name__}: {secondary_exc})"
                ) from secondary_exc
