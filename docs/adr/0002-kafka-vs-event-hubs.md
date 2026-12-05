# ADR 0002: Kafka locally, Event Hubs Kafka endpoint in Azure

## Context

Ingestion publishes `payment.received`; the rules function consumes it and
publishes `payment.cleared` / `exception.raised`. We need a streaming broker
locally and in Azure, with the same client protocol so configuration — not
code — differs between environments.

## Decision

- Local: Apache Kafka (KRaft) container.
- Azure: Event Hubs **Standard** tier, using its Kafka endpoint.
  The Basic tier has no Kafka consumer groups, so Standard is the minimum.

## Consequences

- Same client protocol (Kafka). The .NET producer/consumer code is identical;
  only connection strings and topic/namespace config differ.
- Event Hubs is not Kafka. Consumer-group semantics, partition limits, and
  retention differ. The brief's "configuration differs" is real, not cosmetic.
- Partition key = `paymentId` in both. This preserves per-payment ordering.
- Local advertised listener = `localhost:9092` because clients run on the
  host, not inside compose. See compose file comments.
- Cost: Event Hubs Standard is a paid resource; create for demo sessions only,
  delete afterward.
