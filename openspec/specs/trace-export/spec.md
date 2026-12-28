# Trace Export Specification

## Purpose

Defines where every PETRA service sends its traces, so one payment can be followed end to end in Jaeger locally and in Application Insights on Azure.

## Requirements

### Requirement: Every service can export to Application Insights
All .NET and Python services SHALL export their traces to Application Insights when its connection string is configured.

#### Scenario: Connection string configured
- **WHEN** a service runs with an Application Insights connection string
- **THEN** its traces appear there under that service's own name

#### Scenario: Model calls keep their details
- **WHEN** the triage agent calls a model with Application Insights configured
- **THEN** the exported span includes the model name and token usage

### Requirement: Local trace export is unchanged
Services SHALL export to the configured OTLP endpoint, or the existing local default, when no Application Insights connection string is configured.

#### Scenario: Compose
- **WHEN** the services run on compose with no Application Insights setting
- **THEN** traces appear in Jaeger as before

#### Scenario: Both destinations configured
- **WHEN** both an Application Insights connection string and an OTLP endpoint are configured
- **THEN** traces are sent to both

### Requirement: Trace export failure does not affect payments
A service SHALL continue processing when its trace destination is unavailable.

#### Scenario: Destination unavailable
- **WHEN** the trace destination cannot be reached
- **THEN** uploads, rule processing, triage and approvals still complete

### Requirement: One trace spans the payment flow
Traces SHALL stay connected across services and Kafka whichever destination is used.

#### Scenario: Following an approval
- **WHEN** an approval decision causes the triage agent to resume
- **THEN** the decision, the event and the resumed run appear in the same trace
