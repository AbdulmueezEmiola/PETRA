"""FastAPI service exposing the triage graph.

POST starts a run; GET reads its current status. The graph's only state
change - a human's Approve/Reject - arrives asynchronously through
kafka_resume.py's consumer on the real exception.resolved event; this
service never writes to SQL or Kafka itself.
"""

from __future__ import annotations

from contextlib import asynccontextmanager

from dotenv import load_dotenv

load_dotenv()

from fastapi import FastAPI, HTTPException  # noqa: E402
from google.genai import errors as genai_errors  # noqa: E402
from opentelemetry.instrumentation.fastapi import FastAPIInstrumentor  # noqa: E402

from petra_assistant.api.kafka_resume import (
    start_resume_consumer,
    stop_resume_consumer,
)  # noqa: E402
from petra_assistant.checkpoint.redis_checkpointer import (
    redis_checkpointer,
)  # noqa: E402
from petra_assistant.graph import build_supervisor_graph  # noqa: E402
from petra_assistant.telemetry.otel import setup_telemetry  # noqa: E402

setup_telemetry()


@asynccontextmanager
async def lifespan(app: FastAPI):
    async with redis_checkpointer() as checkpointer:
        app.state.graph = build_supervisor_graph().compile(checkpointer=checkpointer)
        consumer_task = start_resume_consumer(app.state.graph)
        try:
            yield
        finally:
            await stop_resume_consumer(consumer_task)


app = FastAPI(title="PETRA Triage Assistant", lifespan=lifespan)
FastAPIInstrumentor.instrument_app(app)


@app.get("/health")
async def health():
    return {"status": "ok"}


def _thread_config(exception_id: str) -> dict:
    return {"configurable": {"thread_id": exception_id}}


def _finalized_fields(values: dict) -> dict:
    return {
        "status": "finalized",
        "final_status": values["final_status"],
        "recommendation": values.get("recommendation"),
        "reconciliation_finding": values.get("reconciliation_finding"),
        "compliance_verdict": values.get("compliance_verdict"),
        "compliance_flags": values.get("compliance_flags", []),
    }


def _summarize_invoke_result(result: dict) -> dict:
    interrupts = result.get("__interrupt__")
    if interrupts:
        return {"status": "paused", "pending_approval": interrupts[0].value}
    if result.get("final_status"):
        return _finalized_fields(result)
    return {"status": "in_progress", **result}


@app.post("/triage/{exception_id}")
async def start_triage(exception_id: str):
    try:
        result = await app.state.graph.ainvoke(
            {"exception_id": exception_id}, config=_thread_config(exception_id)
        )
    except genai_errors.APIError as exc:
        if exc.code == 429:
            raise HTTPException(status_code=503, detail="model_rate_limited") from exc
        raise HTTPException(status_code=502, detail="model_provider_error") from exc
    return _summarize_invoke_result(result)


@app.get("/triage/{exception_id}")
async def get_triage(exception_id: str):
    snapshot = await app.state.graph.aget_state(_thread_config(exception_id))
    if not snapshot.values:
        raise HTTPException(status_code=404, detail="No triage run for this exception")

    pending = [i for task in snapshot.tasks for i in task.interrupts]
    if pending:
        return {"status": "paused", "pending_approval": pending[0].value}
    if snapshot.values.get("final_status"):
        return _finalized_fields(snapshot.values)
    return {"status": "in_progress", **snapshot.values}
