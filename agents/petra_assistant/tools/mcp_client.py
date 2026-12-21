"""Thin async client for the read-only Petra.Mcp server.

Every call here is read-only: get_exception, list_open_exceptions,
get_similar_resolved_exceptions, and find_expected_payment_matches. There is
no write tool anywhere in this package - the only state change in the whole
system is a human's Approve/Reject, which goes through the existing .NET
approval API.
"""

from __future__ import annotations

import json
import os
from contextlib import asynccontextmanager
from typing import Any

from mcp import ClientSession
from mcp.client.streamable_http import streamable_http_client

from petra_assistant.telemetry.otel import get_tracer


def _server_url() -> str:
    return os.environ.get("MCP_SERVER_URL", "http://localhost:5250/mcp")


@asynccontextmanager
async def _session():
    async with streamable_http_client(_server_url()) as (read_stream, write_stream):
        async with ClientSession(read_stream, write_stream) as session:
            await session.initialize()
            yield session


async def _call_tool(name: str, arguments: dict[str, Any]) -> dict[str, Any]:
    with get_tracer().start_as_current_span(
        f"execute_tool {name}", attributes={"gen_ai.tool.name": name}
    ):
        async with _session() as session:
            result = await session.call_tool(name, arguments)
            text = result.content[0].text
            return json.loads(text)


async def get_exception(exception_id: str) -> dict[str, Any]:
    return await _call_tool("get_exception", {"exceptionId": exception_id})


async def list_open_exceptions(take: int = 20) -> list[dict[str, Any]]:
    result = await _call_tool("list_open_exceptions", {"take": take})
    return result if isinstance(result, list) else []


async def get_similar_resolved_exceptions(exception_id: str, top_k: int = 5) -> list[dict[str, Any]]:
    result = await _call_tool(
        "get_similar_resolved_exceptions", {"exceptionId": exception_id, "topK": top_k}
    )
    return result if isinstance(result, list) else []


async def find_expected_payment_matches(
    end_to_end_id: str, client_id: str, currency: str, amount: float
) -> dict[str, Any]:
    return await _call_tool(
        "find_expected_payment_matches",
        {"endToEndId": end_to_end_id, "clientId": client_id, "currency": currency, "amount": amount},
    )
