#!/usr/bin/env bash
set -euo pipefail

# Starts a Container Apps job, waits for it, prints its log, and fails if it failed.
#
# Usage: run-container-job.sh <job name>
# Required env vars: RESOURCE_GROUP
# Optional: TIMEOUT_SECONDS (default 2100, just over the longest job's own limit),
#           POLL_SECONDS (default 10), LOG_WAIT_SECONDS (default 300)

JOB=$1
POLL_SECONDS=${POLL_SECONDS:-10}

EXECUTION=$(az containerapp job start --name "$JOB" --resource-group "$RESOURCE_GROUP" --query name --output tsv)
echo "Started $EXECUTION"

DEADLINE=$(( SECONDS + ${TIMEOUT_SECONDS:-2100} ))
STATUS=Running
while [[ "$STATUS" == "Running" || "$STATUS" == "Processing" || "$STATUS" == "Unknown" || -z "$STATUS" ]]; do
  if (( SECONDS >= DEADLINE )); then
    STATUS="still running after the time limit"
    break
  fi
  sleep "$POLL_SECONDS"
  STATUS=$(az containerapp job execution show --name "$JOB" --resource-group "$RESOURCE_GROUP" \
    --job-execution-name "$EXECUTION" --query properties.status --output tsv)
done
echo "$EXECUTION: $STATUS"

# The log reaches Log Analytics a few minutes after the job writes it.
WORKSPACE_ID=$(az monitor log-analytics workspace list --resource-group "$RESOURCE_GROUP" --query '[0].customerId' --output tsv)
QUERY="ContainerAppConsoleLogs_CL | where ContainerGroupName_s startswith '$EXECUTION' | order by TimeGenerated asc, _timestamp_d asc | project Log_s"
BODY=$(python3 -c 'import json, sys; print(json.dumps({"query": sys.argv[1]}))' "$QUERY")
LOG_DEADLINE=$(( SECONDS + ${LOG_WAIT_SECONDS:-300} ))
LOG=
while [[ -z "$LOG" ]] && (( SECONDS < LOG_DEADLINE )); do
  # The table itself doesn't exist until the first log arrives, hence "|| true".
  LOG=$(az rest --method post --url "https://api.loganalytics.io/v1/workspaces/$WORKSPACE_ID/query" \
    --resource https://api.loganalytics.io --body "$BODY" \
    --query 'tables[0].rows[].[0]' --output tsv 2>/dev/null || true)
  [[ -n "$LOG" ]] || sleep "$POLL_SECONDS"
done
echo "--- $JOB log ---"
echo "${LOG:-No log arrived in time. Look in Log Analytics for $EXECUTION.}"

[[ "$STATUS" == "Succeeded" ]]
