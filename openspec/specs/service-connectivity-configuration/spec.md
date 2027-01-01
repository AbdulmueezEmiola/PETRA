# Service Connectivity Configuration Specification

## Purpose

Lets the same service images run against local containers or managed cloud services by changing configuration only, and defines how they authenticate to those services and tolerate short database outages.

## Requirements

### Requirement: Local setups need no cloud settings
Every service SHALL run against the local compose and kind environments without any cloud-specific setting being present.

#### Scenario: Payment flow on compose
- **WHEN** the services start against the compose containers with no cloud settings
- **THEN** an uploaded payment file produces exceptions, a triage recommendation and an approval result as it did before this change

#### Scenario: Payment flow on kind
- **WHEN** the services are deployed to kind with the existing connection settings
- **THEN** all pods become ready and the same flow completes

### Requirement: Kafka connections support login and encryption
Every Kafka producer and consumer SHALL use an encrypted, authenticated connection when security settings are configured, and a plain connection when none are.

#### Scenario: Secured broker
- **WHEN** a service is configured with security settings for a broker that requires a login over TLS
- **THEN** it publishes and consumes events through that broker

#### Scenario: Wrong credentials
- **WHEN** the configured password is wrong
- **THEN** no events are exchanged, and the service logs an authentication error that does not contain the password

#### Scenario: No security settings
- **WHEN** no Kafka security settings are configured
- **THEN** the service connects to the local broker as before

### Requirement: Blob and Cosmos support keyless access
Services SHALL authenticate to Blob Storage and Cosmos DB with their managed identity when an endpoint is configured without a key.

#### Scenario: Endpoint without a key
- **WHEN** a service has an endpoint for Blob Storage or Cosmos DB but no key or connection string
- **THEN** it authenticates with its managed identity

#### Scenario: Key configured
- **WHEN** a key or connection string is configured
- **THEN** the service uses it, so the local emulators keep working

#### Scenario: Nothing configured outside Development
- **WHEN** neither an endpoint nor a connection string is configured outside Development
- **THEN** the service fails at startup with a message naming the missing setting

### Requirement: Transient database failures are retried
Services SHALL retry a database operation that fails for a transient reason, repeating its whole transaction.

#### Scenario: Database is resuming
- **WHEN** the database rejects connections briefly while it resumes from a pause
- **THEN** the operation succeeds once the database is available, without the caller resubmitting

#### Scenario: Failure during a transaction
- **WHEN** the connection drops before a transaction commits
- **THEN** the retry stores each payment, ledger entry, exception and outgoing event exactly once

#### Scenario: Commit acknowledgement is lost
- **WHEN** a transaction commits but the connection drops before the service is told
- **THEN** nothing is stored twice and the caller receives the result of the committed operation

### Requirement: Web upstream addresses are configurable
The web image SHALL take the addresses of the APIs it forwards to from its environment, defaulting to the in-cluster addresses used on kind.

#### Scenario: Custom upstreams
- **WHEN** the web container starts with upstream addresses set
- **THEN** file, exception, approval and triage requests reach those addresses, with each upstream's own host name in the request

#### Scenario: Defaults
- **WHEN** no upstream addresses are set
- **THEN** requests go to the existing Kubernetes service addresses
