"""Durable checkpointing for the human_approval interrupt.

Backed by the same Redis container the rest of PETRA already runs. A paused
thread (one per exception_id) survives a FastAPI restart - most LangGraph
tutorials skip this and lose the paused state on restart.
"""

from __future__ import annotations

import os
from contextlib import asynccontextmanager

from langgraph.checkpoint.redis.aio import AsyncRedisSaver


def _redis_url() -> str:
    return os.environ.get("REDIS_URL", "redis://localhost:6379")


@asynccontextmanager
async def redis_checkpointer():
    async with AsyncRedisSaver.from_conn_string(_redis_url()) as checkpointer:
        await checkpointer.asetup()
        yield checkpointer
