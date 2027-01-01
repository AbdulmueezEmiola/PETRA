#!/usr/bin/env bash
set -euo pipefail

# Deletes everything in the platform resource group, then sets a new name suffix
# so that a deployment can follow at once: the deleted vault keeps its old name
# for 7 days.
#
# The group itself stays. Deleting it would also delete the pipeline's
# permissions on it. The pipeline's identities and the signing vault are in
# other groups and aren't touched.
#
# Usage: deploy/scripts/teardown-azure.sh [resource group]

PLATFORM_GROUP=rg-petra-platform
GROUP=${1:-$PLATFORM_GROUP}
TIMEOUT_SECONDS=${TIMEOUT_SECONDS:-3600}
POLL_SECONDS=${POLL_SECONDS:-20}

if [[ "$GROUP" != "$PLATFORM_GROUP" ]]; then
  echo "Refusing: this script only empties $PLATFORM_GROUP, not '$GROUP'." >&2
  exit 1
fi

resource_ids () {
  az resource list --resource-group "$GROUP" --query '[].id' --output tsv
}

environment_count () {
  az containerapp env list --resource-group "$GROUP" --query 'length(@)' --output tsv
}

IDS=$(resource_ids)
echo "Subscription:   $(az account show --query name --output tsv)"
echo "Resource group: $GROUP"
echo "To be deleted:"
echo "${IDS:-  (already empty)}" | sed 's|.*/providers/|  |'
echo
read -r -p "Type the resource group's name to delete all of these: " CONFIRMATION || true
if [[ "${CONFIRMATION:-}" != "$GROUP" ]]; then
  echo "Not confirmed. Nothing was deleted."
  exit 1
fi

DEADLINE=$(( SECONDS + TIMEOUT_SECONDS ))
while true; do
  IDS=$(resource_ids)
  ENVIRONMENTS=$(environment_count)
  if [[ -z "$IDS" && "$ENVIRONMENTS" == "0" ]]; then
    break
  fi
  if (( SECONDS >= DEADLINE )); then
    echo "Still not empty after ${TIMEOUT_SECONDS}s. Run this script again." >&2
    exit 1
  fi
  echo "$(date +%T) $(grep -c . <<<"$IDS" || true) resources left"
  if [[ -n "$IDS" ]]; then
    # One argument per line, because a name can contain spaces: Azure adds an
    # action group called "Application Insights Smart Detection". Given together,
    # az retries those that others still depend on. Any that fail are picked up by
    # the next pass.
    ID_LIST=()
    while IFS= read -r id; do ID_LIST+=("$id"); done <<<"$IDS"
    az resource delete --ids "${ID_LIST[@]}" --output none || true
  fi
  sleep "$POLL_SECONDS"
done

INSTANCE=$(openssl rand -hex 3)
az group update --name "$GROUP" --set tags.instance="$INSTANCE" --output none
echo "$GROUP is empty. The next deployment's names will end in '$INSTANCE'."
