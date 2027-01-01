# Spec Delta

## Purpose

Defines the network boundary around PETRA's Azure platform: data services are reachable only from inside it, while the web application stays available to approved addresses.

## ADDED Requirements

### Requirement: Data services are not reachable from the internet
In private mode, the platform's SQL, Cosmos DB, Storage, Event Hubs, Redis and Key Vault services SHALL refuse connections from outside the platform's network, even with valid credentials.

#### Scenario: Connection from a laptop
- **WHEN** a client on the internet connects to any of these services with valid credentials
- **THEN** the connection is refused

#### Scenario: Checking every service
- **WHEN** the outside check runs
- **THEN** it reports a result for each of the six services and fails if any is reachable

### Requirement: Applications use private addresses
In private mode, PETRA's applications SHALL reach those services through private addresses, without different application settings.

#### Scenario: Name lookup
- **WHEN** a job inside the network looks up any of these services by its normal host name
- **THEN** it gets a private address and can connect

#### Scenario: Private name lookup is broken
- **WHEN** a service's name does not resolve to a private address
- **THEN** the deployment stops before the applications start and names that service

### Requirement: The payment flow works in private mode
The platform SHALL complete the full payment flow in private mode.

#### Scenario: Smoke check
- **WHEN** the deployment check runs in private mode
- **THEN** a payment goes from upload to finalized triage

#### Scenario: Browser access
- **WHEN** a browser at an approved address opens the web application
- **THEN** it works as in public mode, and other addresses are still refused

### Requirement: Private mode is the default
The platform SHALL deploy in private mode unless public mode is chosen explicitly.

#### Scenario: No mode given
- **WHEN** the platform is deployed without a network mode
- **THEN** the six services have public access switched off

### Requirement: Switching modes keeps data
Switching between public and private modes SHALL keep all data in SQL, Cosmos DB and Storage.

#### Scenario: Switching to private
- **WHEN** a working public deployment is switched to private mode
- **THEN** record counts are unchanged and earlier exceptions open with their timelines

#### Scenario: Returning to public
- **WHEN** the switch to private mode fails its check
- **THEN** the platform can be returned to public mode with the same data

### Requirement: Maintenance is possible without public access
The platform SHALL provide a documented way to run a maintenance task against the data services from inside the network.

#### Scenario: Querying the database
- **WHEN** an operator follows the documented steps to run a read-only SQL query in private mode
- **THEN** the query succeeds without enabling public access
