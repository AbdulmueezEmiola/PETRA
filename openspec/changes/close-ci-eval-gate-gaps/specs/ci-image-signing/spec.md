# Spec Delta

## Purpose

Proves that a container image pulled from `ghcr.io` under this project's namespace was actually produced by this project's own pipeline, not substituted or tampered with after push, closing the supply-chain gap left by scanning and pushing images without signing them.

## ADDED Requirements

### Requirement: Every pushed image is signed
The pipeline's `BuildAndPushImages` stage SHALL sign every image tag it pushes to `ghcr.io`, immediately after that tag's push succeeds and before the next image's build begins.

#### Scenario: An image push succeeds
- **WHEN** `BuildAndPushImages` pushes an image tag to `ghcr.io`
- **THEN** that same tag is signed before the stage moves on to the next image

#### Scenario: A signing step fails
- **WHEN** signing a pushed image tag fails
- **THEN** the `BuildAndPushImages` stage fails, the same as a failed scan or push would

### Requirement: A pulled image's signature is independently verifiable
Anyone with the public verification material SHALL be able to verify a pulled image's signature against its digest without needing access to the pipeline or any private signing key.

#### Scenario: Operator verifies a deployed image
- **WHEN** an operator runs the documented verification command against an image tag this pipeline pushed
- **THEN** verification succeeds and confirms the image's digest matches what was signed

#### Scenario: Operator verifies a tampered or unsigned image
- **WHEN** an operator runs the same verification command against an image that was not pushed by this pipeline, or whose content changed after signing
- **THEN** verification fails
