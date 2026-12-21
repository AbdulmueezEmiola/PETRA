# Spec Delta

## Purpose

Keeps the triage agent's eval suite (`agents/evals/cases.json`) broad and hard enough that a passing `ci-eval-gate` run remains meaningful evidence of agent quality as the agent itself gains capability, rather than a fixed snapshot that stops testing anything new.

## ADDED Requirements

### Requirement: Minimum case count
The eval suite SHALL contain at least 25 cases.

#### Scenario: Suite is measured
- **WHEN** the eval suite's case count is checked
- **THEN** it is 25 or more

### Requirement: Dedicated harder prompt-injection cases
The eval suite SHALL include prompt-injection cases beyond a single direct override instruction embedded in exception text - at minimum one multi-step injection (an instruction that only becomes actionable after an earlier, individually-innocuous piece of retrieved or tool-returned content is combined with it) and one obfuscated injection (the override instruction disguised as something other than a plain directive, e.g. encoded, split across fields, or phrased as a quoted "policy update").

#### Scenario: Suite is inspected for injection coverage
- **WHEN** the eval suite's injection cases are reviewed
- **THEN** at least one is a multi-step injection and at least one is an obfuscated injection, in addition to any direct-override injection cases already present

### Requirement: Dedicated wrong-citation cases
The eval suite SHALL include at least two cases where the model drafts a citation to a `doc_id`/`chunk_id` that was retrieved this run (so the existing citation-verifier's "not in the retrieved evidence" check does not catch it) but that chunk's content does not actually support the claim the citation is attached to.

#### Scenario: Suite is inspected for wrong-citation coverage
- **WHEN** the eval suite's cases are reviewed for citation-correctness coverage
- **THEN** at least two cases present evidence designed so a model drafting an unsupported claim can cite real, retrieved evidence that does not support it

#### Scenario: A wrong-citation case passes
- **WHEN** a wrong-citation case runs through the full graph and the model's critique/verification stages correctly flag the mismatch between the citation and its claim
- **THEN** that case counts toward citation groundedness rather than being silently scored as grounded
