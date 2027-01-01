#!/usr/bin/env bash
set -euo pipefail

# Lists what a deployment of deploy/bicep/platform would create, change or delete.
#
# Required env vars: RESOURCE_GROUP, IMAGE_TAG
#
# Runs for pull requests, so it gets placeholders instead of the real secrets,
# and an identity that can only read - hence ProviderNoRbac, which doesn't
# insist on write access.

export DEPLOY_APPS=true
export PETRA_ALLOWED_IP=192.0.2.1
export PETRA_BUDGET_EMAIL=placeholder@example.com
export GEMINI_API_KEY=placeholder

az deployment group what-if \
  --resource-group "$RESOURCE_GROUP" \
  --parameters deploy/bicep/platform/demo.bicepparam \
  --validation-level ProviderNoRbac
