# Operator Authentication Mode Specification

## Purpose

Makes the operator API's authentication scheme a deliberate choice, so that the development header scheme can never become active, or authentication go missing, by accident.

## Requirements

### Requirement: The authentication mode is explicit
The operator API SHALL select its authentication scheme from an explicit setting, independently of the environment name.

#### Scenario: Header mode outside Development
- **WHEN** the API runs as Production with the header mode set
- **THEN** operators and approvers can use the exception and approval endpoints with the development identity headers

#### Scenario: Local development
- **WHEN** the API runs in Development with the repository's default settings
- **THEN** the header mode is active with no extra setup

### Requirement: A missing or unknown mode stops startup
The operator API SHALL refuse to start when the authentication mode is missing or not recognised.

#### Scenario: Mode not set
- **WHEN** the API starts with no authentication mode
- **THEN** it exits with an error naming the setting and its valid values

#### Scenario: Unknown mode
- **WHEN** the API starts with an unrecognised mode
- **THEN** it exits with the same kind of error

### Requirement: Header mode declares its limits
The operator API SHALL log a warning at startup whenever the header mode is active, stating that callers' identities are not verified.

#### Scenario: Header mode is active
- **WHEN** the API starts with the header mode
- **THEN** its startup log contains that warning

### Requirement: Approval rules hold in every mode
The operator API SHALL enforce role checks and the ban on self-approval regardless of the authentication mode.

#### Scenario: Operator tries to decide
- **WHEN** a caller with only the Operator role submits an approval decision
- **THEN** the request is refused

#### Scenario: Self-approval
- **WHEN** the user who requested an approval tries to decide it
- **THEN** the request is refused

#### Scenario: No identity
- **WHEN** a request carries no identity
- **THEN** the exception and approval endpoints refuse it
