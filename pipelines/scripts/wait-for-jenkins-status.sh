#!/usr/bin/env bash
set -euo pipefail

# Polls GitHub's commit-status API for the Jenkins contract-tests result on
# this commit, instead of Azure Pipelines calling into Jenkins directly.
# Jenkins runs on a developer's own machine - unreachable from a
# Microsoft-hosted Azure Pipelines agent in the cloud. Both sides only ever
# need to reach GitHub, which both can, so that's the handoff point: Jenkins
# posts a commit status (pipelines/Jenkinsfile), this script reads it back.
#
# Required env vars:
#   GITHUB_TOKEN  - a token with read access to commit statuses
#   COMMIT_SHA    - the commit to check (Build.SourceVersion)
# Optional:
#   STATUS_CONTEXT        - defaults to jenkins/xml-contract-tests
#   TIMEOUT_SECONDS       - defaults to 900 (15 min)
#   POLL_INTERVAL_SECONDS - defaults to 15

REPO="AbdulmueezEmiola/PETRA"
CONTEXT="${STATUS_CONTEXT:-jenkins/xml-contract-tests}"
TIMEOUT="${TIMEOUT_SECONDS:-900}"
INTERVAL="${POLL_INTERVAL_SECONDS:-15}"
DEADLINE=$(( $(date +%s) + TIMEOUT ))

echo "Waiting for GitHub status '$CONTEXT' on commit $COMMIT_SHA (timeout ${TIMEOUT}s)..."

while true; do
  RESPONSE=$(curl -sf \
    -H "Authorization: Bearer $GITHUB_TOKEN" \
    -H "Accept: application/vnd.github+json" \
    "https://api.github.com/repos/$REPO/commits/$COMMIT_SHA/status")

  STATE=$(echo "$RESPONSE" | python3 -c "
import json, sys
data = json.load(sys.stdin)
state = 'pending'
for s in data.get('statuses', []):
    if s.get('context') == '$CONTEXT':
        state = s.get('state')
        break
print(state)
")

  echo "  status: $STATE"

  case "$STATE" in
    success)
      echo "Jenkins contract tests passed."
      exit 0
      ;;
    failure|error)
      echo "Jenkins contract tests failed (state: $STATE)." >&2
      exit 1
      ;;
  esac

  if [ "$(date +%s)" -ge "$DEADLINE" ]; then
    echo "Timed out after ${TIMEOUT}s waiting for status '$CONTEXT'." >&2
    echo "Check Jenkins picked up this commit: pollSCM runs on a schedule, not instantly." >&2
    exit 1
  fi

  sleep "$INTERVAL"
done
