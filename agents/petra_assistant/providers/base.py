"""The seam Phase 2's automatic fallback plugs into.

Phase 1 ships three concrete providers (Anthropic, Ollama, Gemini) but runs
only one at a time, chosen by router.py. Every node calls providers through
this protocol and through router.get_provider(), never by importing a
concrete provider directly, so adding real fallback-on-error later is a
router change, not a node rewrite.
"""

from __future__ import annotations

from typing import Protocol, TypeVar

from pydantic import BaseModel

SchemaT = TypeVar("SchemaT", bound=BaseModel)


class ModelProvider(Protocol):
    name: str

    async def complete_structured(
        self,
        *,
        system: str,
        user: str,
        schema: type[SchemaT],
        tier: str,
    ) -> SchemaT: ...
