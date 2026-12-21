"""FastAPI shell: POST /review, GET /health.

No database, MCP, or Kafka client anywhere in this service - everything a
review needs arrives in the request body (see schemas.ReviewRequest). This
builds its own model client from its own env config; it does not import
anything from petra_assistant (see design.md decision 6: this service is
deliberately self-contained, a separate process with its own dependency
tree).

Fail-closed on timeout/error is the supervisor's responsibility (its HTTP
call to this service), not this service's own - see design.md decision 7.
"""

from __future__ import annotations

import os
from contextlib import asynccontextmanager

from dotenv import load_dotenv

load_dotenv()

from autogen_core.models import ModelFamily  # noqa: E402
from autogen_ext.models.openai import OpenAIChatCompletionClient  # noqa: E402
from fastapi import FastAPI  # noqa: E402
from opentelemetry.instrumentation.fastapi import FastAPIInstrumentor  # noqa: E402

from compliance_reviewer.review import review  # noqa: E402
from compliance_reviewer.schemas import ReviewRequest, ReviewResponse  # noqa: E402
from compliance_reviewer.telemetry import setup_telemetry  # noqa: E402

setup_telemetry()


def build_model_client() -> OpenAIChatCompletionClient:
    """Points at Gemini's OpenAI-compatible endpoint by default - free tier,
    hosted, via the same free-provider convention as agents/.env.example.
    Needs a real COMPLIANCE_REVIEWER_API_KEY (get one at
    https://aistudio.google.com/apikey). Override
    COMPLIANCE_REVIEWER_BASE_URL/_MODEL/_API_KEY for a different
    OpenAI-API-compatible endpoint, e.g. local Ollama."""
    return OpenAIChatCompletionClient(
        model=os.environ.get("COMPLIANCE_REVIEWER_MODEL", "gemini-3.5-flash-lite"),
        base_url=os.environ.get(
            "COMPLIANCE_REVIEWER_BASE_URL", "https://generativelanguage.googleapis.com/v1beta/openai/"
        ),
        # Non-empty even when unset: the installed openai SDK now validates
        # credentials eagerly in the constructor, not just at call time, so an
        # empty string here would break client construction itself - and with
        # it test_api.py's two fully-deterministic /review paths plus /health,
        # none of which make a real model call (see that file's docstring).
        api_key=os.environ.get("COMPLIANCE_REVIEWER_API_KEY") or "unset",
        model_info={
            "vision": False,
            "function_calling": False,
            "json_output": True,
            "structured_output": True,
            "family": ModelFamily.UNKNOWN,
        },
    )


@asynccontextmanager
async def lifespan(app: FastAPI):
    app.state.model_client = build_model_client()
    try:
        yield
    finally:
        await app.state.model_client.close()


app = FastAPI(title="PETRA Compliance Reviewer", lifespan=lifespan)
FastAPIInstrumentor.instrument_app(app)


@app.get("/health")
async def health():
    return {"status": "ok"}


@app.post("/review", response_model=ReviewResponse)
async def review_endpoint(request: ReviewRequest) -> ReviewResponse:
    return await review(app.state.model_client, request)
