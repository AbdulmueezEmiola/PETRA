# ADR 0006: Azure Container Apps instead of AKS

## Context

The Build Guide planned to deploy PETRA to Azure Kubernetes Service (AKS). PETRA
is eight small containers, seven of them HTTP services and one a background
worker, each running one replica. None of them uses the Kubernetes API.

The Azure budget is a fixed student credit, and the platform is only up for demo
sessions. The full stack already runs on Kubernetes locally: a `kind` cluster
that Argo CD keeps in step with the `petra-gitops` repository.

## Decision

Deploy to Azure Container Apps. This replaces AKS as PETRA's Azure target.

The `kind` and Argo CD path stays as it is. It remains the everyday environment,
and the fallback during the move to Azure.

## Consequences

- No nodes to pay for, patch or size. Ingress, TLS certificates, log collection
  and Key Vault secret references come with the platform.
- Managed identities attach directly to each app. AKS would need workload
  identity: a federated credential and an annotated service account per app.
- The images are the same ones `kind` runs. Only settings differ.
- **Given up: GitOps in Azure.** Argo CD can't manage Container Apps. The
  pipeline deploys Bicep after a manual approval instead, so nothing corrects
  drift between deployments, and a rollback means deploying an earlier commit.
- **Given up: Kubernetes-level control.** There are no network policies, custom
  operators, sidecar injection or choice of node. Access between apps relies on
  internal ingress.
- **Given up: hands-on AKS.** The project shows Kubernetes through `kind`, not
  through a managed cluster.
- The subscription allows one Container Apps environment, so there is no separate
  staging environment.

What would change this decision: needing the Kubernetes API or an operator,
network policy between services, special node types, or enough services that
shared nodes cost less than paying per container.

- Interview answer: "Eight containers with no use for the Kubernetes API don't
  justify running a cluster. I kept Kubernetes and GitOps where they're free, in
  kind, and the images are identical, so moving to AKS would be new manifests
  and not new code."
