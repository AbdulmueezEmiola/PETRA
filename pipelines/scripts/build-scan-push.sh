#!/usr/bin/env bash
set -euo pipefail

# Builds, scans, pushes and (by default) signs every PETRA image.
#
# Required env vars:
#   GHCR_OWNER   - lowercase GitHub owner for the ghcr.io image path
#   IMAGE_TAG    - the tag to push (Build.SourceVersion - the full commit SHA)
#   SIGN_IMAGES  - "false" pushes unsigned images; anything else signs them
# Required when signing:
#   SIGNING_KEY_VAULT_NAME, SIGNING_KEY_NAME

# Scoped to CRITICAL, with --ignore-unfixed: a real policy
# choice, not a cut corner - HIGH findings in base-image OS
# packages are common and would make this pipeline fail on
# almost every run for issues this project can't act on
# directly; CRITICAL-with-a-fix is the actionable bar.
#
# Trivy's DB is cached across all 8 scans (one container per
# scan otherwise re-downloads it from scratch every time), and
# each image is removed from the agent's local disk right
# after it's pushed - a Microsoft-hosted agent's disk is
# limited, and 8 full .NET images plus 8 fresh ~150MB DB
# downloads exhausts it partway through without this.
#
# --scanners vuln only: secret scanning is already covered on
# our own source by gitleaks and Semgrep's p/secrets in the
# Security stage. Scanning built *images* for secrets also
# scans every vendored third-party dependency's source, which
# is how an upstream SDK's own docstring (an example value
# like {"type": "default"}, not a real credential) tripped
# Trivy's secret detector here.
mkdir -p .trivycache
# --provenance=false --sbom=false: GHCR denies the push of
# BuildKit's default attestation manifest on the *first* push
# of a brand-new package (confirmed empirically - agent, a
# package never pushed before, hit "error from registry:
# denied" right after every layer pushed; the 5 already-
# existing packages push fine with attestations on). Nothing
# downstream (Argo CD, kind) consumes these, so disabling them
# everywhere avoids the problem for every image, not just the
# one that happened to hit it first.
#
# When signing, the AzureCLI@2 task already logged in as
# imageSigningServiceConnection's managed identity before this
# script runs; cosign's Azure KMS backend picks that up via
# the Azure SDK's default credential chain falling back to
# the active `az` CLI session - no extra auth wiring needed.
build_scan_push () {
  local dockerfile=$1 tag=$2 target=${3:-}
  if [ -n "$target" ]; then
    docker build --provenance=false --sbom=false -f "$dockerfile" --target "$target" -t "$tag" .
  else
    docker build --provenance=false --sbom=false -f "$dockerfile" -t "$tag" .
  fi
  docker run --rm -v /var/run/docker.sock:/var/run/docker.sock \
    -v "$(pwd)/.trivycache:/root/.cache/trivy" \
    aquasec/trivy image --scanners vuln --severity CRITICAL --exit-code 1 --ignore-unfixed "$tag"
  docker push "$tag"
  # --tlog-upload=false: cosign uploads to the public Rekor transparency
  # log by default even for KMS-backed signing, which this project
  # deliberately doesn't depend on (the whole reason this is Key Vault
  # signing, not keyless - see design.md). Skip it, don't just ignore it
  # on verify.
  #
  # --use-signing-config=false: cosign 3.x defaults --use-signing-config
  # to true even when it's never passed, and that default alone conflicts
  # with --tlog-upload=false ("is not supported with --signing-config or
  # --use-signing-config" - see cmd/cosign/cli/signcommon/common.go in
  # sigstore/cosign). Disabling it drops back to the legacy flow, which
  # never contacts Fulcio/Rekor anyway since this signs with a static KMS
  # key, not an OIDC-issued cert.
  if [ "$SIGN_IMAGES" != "false" ]; then
    cosign sign --key "azurekms://${SIGNING_KEY_VAULT_NAME}.vault.azure.net/${SIGNING_KEY_NAME}" --tlog-upload=false --use-signing-config=false --yes "$tag"
  fi
  docker rmi -f "$tag" >/dev/null
}

build_scan_push deploy/docker/Dockerfile.ingestion-api        "ghcr.io/${GHCR_OWNER}/ingestion-api:${IMAGE_TAG}"
build_scan_push deploy/docker/Dockerfile.ingestion-api        "ghcr.io/${GHCR_OWNER}/ingestion-api:migrate-${IMAGE_TAG}" migrate
build_scan_push deploy/docker/Dockerfile.operations-api       "ghcr.io/${GHCR_OWNER}/operations-api:${IMAGE_TAG}"
build_scan_push deploy/docker/Dockerfile.mcp                  "ghcr.io/${GHCR_OWNER}/mcp:${IMAGE_TAG}"
build_scan_push deploy/docker/Dockerfile.corebanking-mock     "ghcr.io/${GHCR_OWNER}/corebanking-mock:${IMAGE_TAG}"
build_scan_push deploy/docker/Dockerfile.processing-functions "ghcr.io/${GHCR_OWNER}/processing-functions:${IMAGE_TAG}"
build_scan_push deploy/docker/Dockerfile.agent                "ghcr.io/${GHCR_OWNER}/agent:${IMAGE_TAG}"
build_scan_push deploy/docker/Dockerfile.web                  "ghcr.io/${GHCR_OWNER}/web:${IMAGE_TAG}"
build_scan_push deploy/docker/Dockerfile.compliance-reviewer  "ghcr.io/${GHCR_OWNER}/compliance-reviewer:${IMAGE_TAG}"
