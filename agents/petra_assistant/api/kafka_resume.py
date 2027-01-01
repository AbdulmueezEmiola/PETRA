"""Background Kafka consumer that resumes paused triage runs.

Reads the same exception.resolved topic every other PETRA consumer reads -
read-only; the .NET ApprovalsController/ApprovalService is what actually
produced the event through the existing outbox pattern. On receipt, this
resumes the matching paused thread (thread_id = exceptionId) with the
human's real decision - the only path by which a paused run ever continues.
"""

from __future__ import annotations

import asyncio
import json
import logging
import os

from confluent_kafka import Consumer
from langgraph.types import Command
from opentelemetry.propagate import extract

from petra_assistant.telemetry.otel import get_tracer

logger = logging.getLogger(__name__)

_TOPIC = "exception.resolved"
_GROUP_ID = "petra-triage-agent"


def _bootstrap_servers() -> str:
    return os.environ.get("KAFKA_BOOTSTRAP_SERVERS", "localhost:9092")


def _consumer_config() -> dict:
    config = {
        "bootstrap.servers": _bootstrap_servers(),
        "group.id": _GROUP_ID,
        "auto.offset.reset": "earliest",
        "enable.auto.commit": True,
    }
    # Same values as the .NET services' Kafka:* settings (KafkaClientSettings.cs).
    # With none set, the connection is plain, as the local broker expects.
    for prop, variable in {
        "security.protocol": "KAFKA_SECURITY_PROTOCOL",
        "sasl.mechanism": "KAFKA_SASL_MECHANISM",
        "sasl.username": "KAFKA_SASL_USERNAME",
        "sasl.password": "KAFKA_SASL_PASSWORD",
    }.items():
        if value := os.environ.get(variable):
            config[prop] = value
    return config


def _make_consumer() -> Consumer:
    return Consumer(_consumer_config())


async def _has_pending_interrupt(graph, config: dict) -> bool:
    state = await graph.aget_state(config)
    return any(task.interrupts for task in state.tasks)


async def _resume_loop(graph) -> None:
    consumer = _make_consumer()
    consumer.subscribe([_TOPIC])
    loop = asyncio.get_running_loop()
    try:
        while True:
            msg = await loop.run_in_executor(None, consumer.poll, 1.0)
            if msg is None:
                continue
            if msg.error():
                logger.warning("Kafka consumer error: %s", msg.error())
                continue

            envelope = json.loads(msg.value())
            data = envelope["data"]
            exception_id = data["exceptionId"]
            config = {"configurable": {"thread_id": exception_id}}

            if not await _has_pending_interrupt(graph, config):
                # Either no triage run was ever started for this exception, or it
                # already finalized - nothing paused here to resume.
                continue

            # The exception.resolved event carries the approval decision's
            # traceparent header (written by ApprovalService -> outbox ->
            # OutboxPublisher -> KafkaProducer). Extracting it links this span
            # to that trace instead of rooting a fresh one.
            headers = {key: value.decode("utf-8") for key, value in (msg.headers() or []) if value is not None}
            parent_context = extract(headers)

            with get_tracer().start_as_current_span(
                "agent.resume", context=parent_context, attributes={"exception_id": exception_id}
            ):
                try:
                    await graph.ainvoke(
                        Command(
                            resume={
                                "decision": data["decision"],
                                "decided_by": data["decidedBy"],
                                "decision_reason": data.get("reason"),
                            }
                        ),
                        config=config,
                    )
                    logger.info("Resumed triage run for exception %s", exception_id)
                except Exception:
                    logger.exception("Failed to resume triage run for exception %s", exception_id)
    except asyncio.CancelledError:
        pass
    finally:
        consumer.close()


def start_resume_consumer(graph) -> asyncio.Task:
    return asyncio.create_task(_resume_loop(graph))


async def stop_resume_consumer(task: asyncio.Task) -> None:
    task.cancel()
    try:
        await task
    except asyncio.CancelledError:
        pass
