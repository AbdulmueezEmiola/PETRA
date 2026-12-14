"""The protocol every concrete provider implements, including
FallbackProvider, which composes two of them behind the same interface.

Three concrete providers exist (Anthropic, Ollama, Gemini). Every node calls
providers through this protocol and through router.get_provider(), never by
importing a concrete provider directly, so router.py deciding whether to
wrap the active provider in a fallback is a router change, not a node
rewrite.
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
