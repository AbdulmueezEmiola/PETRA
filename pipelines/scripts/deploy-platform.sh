#!/usr/bin/env bash
set -euo pipefail

# Deploys deploy/bicep/platform, with or without the apps.
#
# Required env vars:
#   RESOURCE_GROUP
#   DEPLOY_APPS  - "true" or "false"
#   IMAGE_TAG, PETRA_ALLOWED_IP, PETRA_BUDGET_EMAIL, GEMINI_API_KEY
#                - read by demo.bicepparam, so no secret appears in a command line

# Azure DevOps passes an undefined variable through as its literal name.
for name in PETRA_ALLOWED_IP PETRA_BUDGET_EMAIL GEMINI_API_KEY; do
  if [[ -z "${!name}" || "${!name}" == "\$("* ]]; then
    echo "Pipeline variable $name is not set." >&2
    exit 1
  fi
done

# Azure rejects a new start date on an existing budget, so keep the one it has.
BUDGET_START=$(az rest --method get \
  --url "/subscriptions/{subscriptionId}/resourceGroups/$RESOURCE_GROUP/providers/Microsoft.Consumption/budgets/budget-petra-platform?api-version=2023-11-01" \
  --query properties.timePeriod.startDate --output tsv 2>/dev/null || true)
BUDGET_START=${BUDGET_START:0:10}

WEB_URL=$(az deployment group create \
  --resource-group "$RESOURCE_GROUP" \
  --name "petra-platform-apps-$DEPLOY_APPS" \
  --parameters deploy/bicep/platform/demo.bicepparam \
  --parameters budgetStartDate="${BUDGET_START:-$(date -u +%Y-%m-01)}" \
  --query properties.outputs.webUrl.value --output tsv)

if [ "$DEPLOY_APPS" = "true" ]; then
  echo "Web app: $WEB_URL (only from the approved address)"
fi
