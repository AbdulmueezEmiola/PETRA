#!/usr/bin/env bash
set -euo pipefail

# Clones petra-gitops, rewrites every image reference this build just pushed
# to ghcr.io, and commits+pushes - the one write this pipeline makes outside
# this repo. Argo CD reacts to that commit, not to anything here directly
# (see deploy/k8s/README.md's "Git source" section for why there are two
# repos at all).
#
# Required env vars:
#   GITOPS_PAT  - a PAT with repo scope for AbdulmueezEmiola/petra-gitops
#   IMAGE_TAG   - the tag just pushed (Build.SourceVersion - the full commit SHA)
#   GHCR_OWNER  - lowercase GitHub owner for the ghcr.io image path

GITOPS_REPO="github.com/AbdulmueezEmiola/petra-gitops.git"
WORKDIR=$(mktemp -d)
trap 'rm -rf "$WORKDIR"' EXIT

git clone --depth 1 "https://x-access-token:${GITOPS_PAT}@${GITOPS_REPO}" "$WORKDIR"
cd "$WORKDIR"

# Matched on the image *name*, not the current tag/registry - after the
# first run, the file no longer says "petra/ingestion-api:dev", it says
# "ghcr.io/.../ingestion-api:<previous-sha>". Matching on the name keeps
# this idempotent across every run, not just the first.
bump_image_line () {
  local file=$1 name=$2 new_image=$3
  sed -i -E "s|image: .*/?${name}:[^[:space:]]+|image: ${new_image}|" "$file"
}

bump_image_line "k8s/30-app-ingestion-api.yaml"        "ingestion-api"        "ghcr.io/${GHCR_OWNER}/ingestion-api:${IMAGE_TAG}"
bump_image_line "k8s/30-app-operations-api.yaml"       "operations-api"       "ghcr.io/${GHCR_OWNER}/operations-api:${IMAGE_TAG}"
bump_image_line "k8s/30-app-mcp.yaml"                  "mcp"                  "ghcr.io/${GHCR_OWNER}/mcp:${IMAGE_TAG}"
bump_image_line "k8s/30-app-corebanking-mock.yaml"     "corebanking-mock"     "ghcr.io/${GHCR_OWNER}/corebanking-mock:${IMAGE_TAG}"
bump_image_line "k8s/30-app-processing-functions.yaml" "processing-functions" "ghcr.io/${GHCR_OWNER}/processing-functions:${IMAGE_TAG}"
bump_image_line "k8s/30-app-web.yaml"                  "web"                  "ghcr.io/${GHCR_OWNER}/web:${IMAGE_TAG}"
bump_image_line "k8s/30-app-compliance-reviewer.yaml"  "compliance-reviewer" "ghcr.io/${GHCR_OWNER}/compliance-reviewer:${IMAGE_TAG}"
bump_image_line "k8s/40-job-db-migrate.yaml"           "ingestion-api"        "ghcr.io/${GHCR_OWNER}/ingestion-api:migrate-${IMAGE_TAG}"

sed -i -E \
  -e "s|^  repository: .*|  repository: ghcr.io/${GHCR_OWNER}/agent|" \
  -e "s|^  tag: .*|  tag: ${IMAGE_TAG}|" \
  k8s/charts/petra-assistant/values.yaml

# imagePullPolicy: Never only makes sense for kind, which loads images
# straight from the local Docker cache. These are now real pushed images in
# a real registry, so pods need to actually pull them.
sed -i -E "s|imagePullPolicy: Never|imagePullPolicy: IfNotPresent|" k8s/30-app-*.yaml k8s/40-job-db-migrate.yaml
sed -i -E "s|^  pullPolicy: Never|  pullPolicy: IfNotPresent|" k8s/charts/petra-assistant/values.yaml

git config user.name "petra-ci"
git config user.email "petra-ci@users.noreply.github.com"
git add -A

if git diff --cached --quiet; then
  echo "No image tag changes to commit."
  exit 0
fi

git commit -m "Bump image tags to ${IMAGE_TAG}

Pushed by Azure Pipelines from AbdulmueezEmiola/PETRA@${IMAGE_TAG}."
git push origin main
