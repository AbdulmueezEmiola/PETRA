"""Runs one payment through PETRA end to end: upload, exception, triage,
approval, finalized triage and audit timeline. Exits 1 naming the failed step.

In Azure it runs as a Container Apps job (deploy/bicep/platform/modules/smoke-job.bicep).
Against local services: python3 deploy/scripts/smoke_check.py

Standard library only, because the job passes this file to a stock Python.
It calls the internal services directly, so it doesn't cover `web`.
"""

import json
import os
import socket
import sys
import time
import urllib.error
import urllib.request
import uuid
from datetime import date, timedelta

INGESTION = os.environ.get("INGESTION_API_URL", "http://localhost:5198")
OPERATIONS = os.environ.get("OPERATIONS_API_URL", "http://localhost:5219")
ASSISTANT = os.environ.get("ASSISTANT_URL", "http://localhost:8000")

# Scales every time limit, to fail faster when testing this script itself.
TIME_SCALE = float(os.environ.get("SMOKE_TIME_SCALE", "1"))

# Two people, because PETRA refuses an approval by whoever requested it.
OPERATOR = {"X-Dev-User": "smoke-operator", "X-Dev-Role": "Operator"}
APPROVER = {"X-Dev-User": "smoke-approver", "X-Dev-Role": "Approver"}


class StepFailed(Exception):
    pass


def call(method, url, body=None, headers=None, timeout=30):
    """Returns (status, parsed body). Status is None if there was no response."""
    headers = dict(headers or {})
    if isinstance(body, dict):
        body = json.dumps(body)
        headers["Content-Type"] = "application/json"
    data = body.encode() if body is not None else None
    request = urllib.request.Request(url, data=data, headers=headers, method=method)
    try:
        # The URLs come from this job's own settings, not from user input.
        # nosemgrep: python.lang.security.audit.dynamic-urllib-use-detected.dynamic-urllib-use-detected
        with urllib.request.urlopen(request, timeout=timeout) as response:
            status, text = response.status, response.read().decode()
    except urllib.error.HTTPError as error:
        status, text = error.code, error.read().decode(errors="replace")
    except (urllib.error.URLError, socket.timeout, ConnectionError) as error:
        return None, str(error)
    try:
        return status, json.loads(text)
    except ValueError:
        return status, text


def wait_for(limit_seconds, attempt, every=3):
    """Calls attempt() until it returns something, or fails with its last problem.

    attempt returns (result, problem); a None result means try again.
    """
    deadline = time.monotonic() + limit_seconds * TIME_SCALE
    while True:
        result, problem = attempt()
        if result is not None:
            return result
        if time.monotonic() + every > deadline:
            raise StepFailed(f"not done within {limit_seconds * TIME_SCALE:.0f}s; last result: {problem}")
        time.sleep(every)


def expect(status, body, wanted):
    if status != wanted:
        raise StepFailed(f"expected HTTP {wanted}, got {status}: {body}")
    return body


def german_iban(account, valid):
    bban = str(account).zfill(18)[-18:]
    check = 98 - int(bban + "131400") % 97  # 1314 is "DE" as digits
    return f"DE{check if valid else (check + 1) % 100:02d}{bban}"


def payment_file(seed):
    # INV-1002 with this amount matches a seeded expected payment, so the bad IBAN
    # is the only rule it breaks. The IBAN is new each run; a repeat would also
    # be a DUPLICATE.
    return f"""<?xml version="1.0" encoding="UTF-8"?>
<PaymentFile xmlns="urn:petra:payments:v1" fileId="F-SMOKE-{seed}" clientId="ACME">
  <Payment>
    <EndToEndId>INV-1002</EndToEndId>
    <DebtorIban>GB82WEST12345698765432</DebtorIban>
    <CreditorIban>{german_iban(seed, valid=False)}</CreditorIban>
    <Amount currency="EUR">980.50</Amount>
    <ValueDate>{date.today() + timedelta(days=7)}</ValueDate>
  </Payment>
</PaymentFile>
"""


def check_health(state):
    for name, url in (("ingestion-api", INGESTION), ("operations-api", OPERATIONS), ("agent", ASSISTANT)):
        def healthy():
            status, body = call("GET", f"{url}/health", timeout=10)
            return (True if status == 200 else None), f"{name} returned {status}: {body}"
        wait_for(300, healthy)


def upload(state):
    body = expect(
        *call("POST", f"{INGESTION}/api/files", payment_file(time.time_ns() // 1_000_000),
              {"Content-Type": "application/xml"}, timeout=90),
        202,
    )
    state["file"] = body["fileId"]


def wait_for_exception(state):
    def raised():
        status, body = call("GET", f"{OPERATIONS}/api/exceptions?fileId={state['file']}", headers=OPERATOR)
        items = body.get("items") if status == 200 else None
        return (items[0] if items else None), f"HTTP {status}: {body}"
    found = wait_for(120, raised)
    if found["ruleCode"] != "IBAN_CHECKSUM":
        raise StepFailed(f"expected an IBAN_CHECKSUM exception, got {found['ruleCode']}")
    state["exception"] = found["exceptionId"]


def triage(state):
    url = f"{ASSISTANT}/triage/{state['exception']}"
    rate_limited = False

    def paused():
        nonlocal rate_limited
        # Several model calls. Azure cuts the request off at 240s while the run
        # itself may still finish, so look for its result before starting another.
        status, body = call("GET", url)
        if status != 200:
            status, body = call("POST", url, timeout=230)
        if status == 200 and body.get("status") == "paused":
            return body["pending_approval"], None
        rate_limited = isinstance(body, dict) and body.get("detail") == "model_rate_limited"
        return None, f"HTTP {status}: {body}"

    try:
        pending = wait_for(600, paused, every=20 * min(TIME_SCALE, 1))
    except StepFailed as error:
        if rate_limited:
            raise StepFailed(
                "RATE LIMITED: the model provider refused calls for quota reasons. "
                "The deployment itself is not the cause; run the check again later."
            ) from error
        raise
    if not pending.get("recommendation"):
        raise StepFailed(f"paused without a recommendation: {pending}")


def request_approval(state):
    body = expect(
        *call("POST", f"{OPERATIONS}/api/exceptions/{state['exception']}/approval-requests", headers=OPERATOR),
        201,
    )
    state["approval"] = body["approvalRequestId"]


def approve(state):
    body = expect(
        *call("POST", f"{OPERATIONS}/api/approvals/{state['approval']}/decision",
              {"decision": "Approve", "reason": "Smoke check"},
              {**APPROVER, "Idempotency-Key": str(uuid.uuid4())}),
        200,
    )
    if body["status"] != "Approved":
        raise StepFailed(f"expected Approved, got {body}")


def wait_for_finalized(state):
    def finalized():
        status, body = call("GET", f"{ASSISTANT}/triage/{state['exception']}")
        done = status == 200 and body.get("status") == "finalized"
        return (True if done else None), f"HTTP {status}: {body}"
    wait_for(120, finalized)


def check_timeline(state):
    wanted = {"payment.received", "exception.raised", "exception.resolved"}

    def complete():
        status, body = call("GET", f"{OPERATIONS}/api/exceptions/{state['exception']}/timeline", headers=OPERATOR)
        if status != 200:
            return None, f"HTTP {status}: {body}"
        missing = wanted - {event["eventType"] for event in body}
        return (None if missing else True), f"missing {sorted(missing)}"
    wait_for(60, complete)


STEPS = [
    ("services healthy", check_health),
    ("upload payment file", upload),
    ("exception raised", wait_for_exception),
    ("triage pauses with a recommendation", triage),
    ("request approval", request_approval),
    ("approve", approve),
    ("triage finalizes", wait_for_finalized),
    ("audit timeline complete", check_timeline),
]


def main():
    state = {}
    for number, (name, step) in enumerate(STEPS, 1):
        started = time.monotonic()
        label = f"[{number}/{len(STEPS)}] {name}"
        try:
            step(state)
        except Exception as error:  # Anything unexpected must still name its step.
            detail = error if isinstance(error, StepFailed) else f"{type(error).__name__}: {error}"
            print(f"FAILED {label}: {detail}", flush=True)
            return 1
        print(f"ok     {label} ({time.monotonic() - started:.1f}s)", flush=True)
    print("SMOKE CHECK PASSED", flush=True)
    return 0


if __name__ == "__main__":
    sys.exit(main())
