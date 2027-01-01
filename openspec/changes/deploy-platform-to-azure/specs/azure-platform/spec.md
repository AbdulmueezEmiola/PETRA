# Spec Delta

## Purpose

Defines what the Azure deployment of PETRA provides: the complete payment flow running on managed services, with restricted access, protected credentials and end-to-end traces.

## ADDED Requirements

### Requirement: The full payment flow works on Azure
The Azure platform SHALL support the complete flow from uploading a payment file to a finalized triage run.

#### Scenario: Upload to approval
- **WHEN** a payment file containing an invalid payment is uploaded
- **THEN** an exception appears in the queue, triage pauses with a recommendation, an approver's decision releases or rejects the payment, and the triage run finalizes

#### Scenario: Audit timeline
- **WHEN** that flow completes
- **THEN** the exception's timeline shows each event for the payment

### Requirement: The platform is defined entirely as code
Every platform resource SHALL be created from templates in the repository, with region, names and sizes supplied as parameters.

#### Scenario: Fresh deployment
- **WHEN** the templates are deployed to an empty platform resource group
- **THEN** all platform resources are created without manual changes in the portal

#### Scenario: Different region
- **WHEN** the region parameter is changed to another allowed region
- **THEN** the same templates deploy there without edits

### Requirement: Only the web application is reachable
The platform SHALL expose only the web application, and only to approved IP addresses.

#### Scenario: Approved address
- **WHEN** a browser at an approved address opens the web application
- **THEN** it loads and can use the file, exception, approval and triage functions

#### Scenario: Other address
- **WHEN** a request comes from any other address
- **THEN** it is refused before reaching the application

#### Scenario: Internal service
- **WHEN** a request from the internet targets any other PETRA service directly
- **THEN** it does not reach that service

### Requirement: Credentials are not stored in configuration
The platform SHALL use managed identities where the services support them, and SHALL otherwise supply secrets only from Key Vault.

#### Scenario: Inspecting an application
- **WHEN** an application's configuration and the deployment's outputs are inspected
- **THEN** they contain no password, key or credential-bearing connection string

#### Scenario: Database password login
- **WHEN** a client tries to log in to the SQL database with a username and password
- **THEN** the login is refused

### Requirement: Each application has only the access it needs
Each application SHALL use its own identity, limited to the data and secrets it uses.

#### Scenario: Tool server attempts a write
- **WHEN** the MCP tool server's identity attempts to change data in the SQL database
- **THEN** the database refuses it

#### Scenario: Reading another application's secret
- **WHEN** an application's identity requests a vault secret it does not use
- **THEN** the vault refuses it

### Requirement: Traces are visible in Application Insights
The platform SHALL send every service's traces to Application Insights as one connected trace per flow.

#### Scenario: Viewing a payment
- **WHEN** a payment has been uploaded on Azure
- **THEN** one trace shows the upload, its Kafka events and every consumer that handled them

#### Scenario: Viewing a decision
- **WHEN** an approval decision has been made on Azure
- **THEN** one trace shows the decision, its event and the resumed triage run
