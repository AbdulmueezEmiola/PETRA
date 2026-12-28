# Tasks

## 1. Kafka connection settings

- [x] 1.1 Add a shared Kafka settings helper in `src/Petra.Infrastructure/Messaging/` that applies the security protocol, SASL mechanism, username and password from configuration. Verify with unit tests for "nothing set" (plain connection) and "all set".
- [x] 1.2 Use the helper for every producer and consumer in `Petra.Ingestion.Api`, `Petra.Operations.Api` and `Petra.Processing.Functions`. Verify that `grep -rn "new ProducerConfig\|new ConsumerConfig" src` finds matches only in the helper.
- [x] 1.3 Read the equivalent `KAFKA_*` variables in `agents/petra_assistant/api/kafka_resume.py`. Verify with a pytest covering both the plain and secured settings.
- [x] 1.4 Add an integration test that publishes and consumes through a SASL-enabled Kafka container, plus one with a wrong password that checks the password is not logged. Verify both pass.
- [x] 1.5 Document the settings in `agents/.env.example` and the README. Verify the names match the code.

## 2. Blob and Cosmos credentials

- [x] 2.1 Add shared Blob and Cosmos client factories in `Petra.Infrastructure` that use a configured key or connection string, otherwise the endpoint with `DefaultAzureCredential`, otherwise fail outside Development. Keep the emulator certificate bypass gated on Development. Verify with unit tests for each branch.
- [x] 2.2 Use the factories in `Ingestion.Api`, `Operations.Api` and `Processing.Functions`. Verify the existing storage and audit integration tests pass against Azurite and the Cosmos emulator.

## 3. SQL retries

- [x] 3.1 Move `DbContext` registration into one shared method with transient retries enabled, and use it in all four services that access SQL. Verify the solution builds and unit tests pass.
- [x] 3.2 Run the transactions in `FilesController`, `PaymentReceivedHandler` and `ApprovalService` (two) inside the execution strategy, with IDs created before the retried block and the change tracker cleared per attempt. Verify the existing integration tests pass.
- [x] 3.3 Add integration tests that force a transient failure before commit and a lost acknowledgement after commit, for upload, rule processing and approval. Verify each stores its rows once and that callers get the committed result.

## 4. Authentication mode

- [x] 4.1 Replace the `IsDevelopment()` check in `Petra.Operations.Api/Program.cs` with a validated `Auth:Mode` setting supporting `DevHeader`, including the startup warning. Set it in `appsettings.Development.json`. Verify with tests for Production plus `DevHeader`, a missing mode and an unknown mode.
- [x] 4.2 Verify role checks, self-approval and missing-identity refusals still pass with the API running as Production plus `DevHeader`.
- [x] 4.3 Set `Auth__Mode` explicitly in `deploy/k8s/30-app-operations-api.yaml` and in the same file in `petra-gitops`. Verify the pod becomes ready after an Argo CD sync.
- [x] 4.4 Document the setting and its limits in the README's known-gaps section. Verify the text says identity is not verified.

## 5. Trace export

- [x] 5.1 Move the Azure Monitor exporter reference to `Petra.Infrastructure`, extend `OtelSetup` with the destination rules in `design.md`, and remove the separate block in `Processing.Functions`. Verify with unit tests for each combination of settings.
- [x] 5.2 Check that the Azure Monitor exporter resolves with the pinned OpenTelemetry version in both Python projects, aligning versions together if not. Verify both lock files install cleanly, using `env -u VIRTUAL_ENV` for `compliance_reviewer`.
- [x] 5.3 Add the same destination rules to `petra_assistant/telemetry/otel.py` and `compliance_reviewer/telemetry.py`. Verify with pytest in both projects.
- [x] 5.4 Verify on compose that one payment's full trace still appears in Jaeger, and that stopping Jaeger does not stop the payment flow.

## 6. Web upstreams

- [x] 6.1 Turn `deploy/docker/nginx.conf` into a template with one variable per upstream, Kubernetes defaults in `Dockerfile.web`, substitution limited to those variables, the upstream's own `Host`, and a longer `/triage` timeout. Verify `nginx -t` passes in the built image with both default and custom values.
- [x] 6.2 Run the image with custom upstreams pointing at stub servers. Verify each route arrives at the right stub with the expected host name.

## 7. Local regression check

- [x] 7.1 Run all .NET, agent, compliance-reviewer and Angular tests. Verify all pass.
- [x] 7.2 Run upload, exception, triage, approval and resume on compose. Verify the payment is released and the timeline is complete.
- [x] 7.3 Repeat 7.2 on kind with freshly built images. Verify the same result.

## Workflow follow-up

- Archive this change before `deploy-platform-to-azure` is applied, so its requirements are in the main specs.
