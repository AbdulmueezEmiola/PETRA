"""Seventh graph node: records the terminal state.

No write tool here either - the human's decision already reached SQL and
Kafka through the .NET approval API before this node ever runs; finalize
only records that outcome in this run's own state.
"""

from __future__ import annotations

from petra_assistant.state import TriageState
from petra_assistant.telemetry.otel import traced_node


@traced_node("finalize")
async def finalize(state: TriageState) -> dict:
    return {"final_status": state.get("decision", "Unknown")}
