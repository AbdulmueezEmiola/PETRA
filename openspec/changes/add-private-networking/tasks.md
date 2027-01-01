# Tasks

## 1. Early tests

- [ ] 1.1 Register `Microsoft.Network` if needed and check the endpoint types and DNS zones in `design.md` against Microsoft's current table. Verify the table is correct or corrected.
- [ ] 1.2 In a temporary resource group, test an app that reads a secret from a vault with public access off, through a private endpoint. This uses the only Container Apps environment, so run it while the platform is torn down. Verify the app starts and restarts successfully several times, then delete the group.
- [ ] 1.3 Record the result in `design.md`. If it was unreliable, update the design and spec with the vault exception before continuing. Verify `openspec validate add-private-networking --strict` passes.

## 2. Templates

- [ ] 2.1 Add the network module with its two subnets and attach the Container Apps environment to it in private mode. Verify `az bicep build` passes and a public-mode what-if shows no changes.
- [ ] 2.2 Add the private endpoint module and use it for the six services. Verify a private-mode what-if lists six endpoints, six zones and their links.
- [ ] 2.3 Switch off public access on the six services in private mode, removing the SQL firewall rule. Verify in the compiled template.
- [ ] 2.4 Make the apps and jobs depend on the endpoints and DNS, and include the mode in the environment's name. Verify in the compiled template.

## 3. Isolation checks

- [ ] 3.1 Add an inside check as a job that tests name lookup and connection for each service, run by the pipeline before the apps are deployed. Verify it fails and names the service when one DNS link is removed.
- [ ] 3.2 Add `deploy/scripts/check-public-access.sh`, which tries each service from outside. Verify that it reports all six as reachable in public mode, so that a later refusal means something.
- [ ] 3.3 Document both checks in the runbook. Verify the commands run as written.

## 4. Switching and operations

- [ ] 4.1 Write the switch and rollback steps in the runbook, including the wait for the old environment to be deleted. Verify each step has a command and an expected result.
- [ ] 4.2 Add and document a maintenance job for running a SQL query inside the network. Verify that a read-only query works in private mode.
- [ ] 4.3 Check that teardown removes the network, endpoints and DNS zones. Verify the group is empty after a private-mode teardown.

## 5. Switch the live platform

- [ ] 5.1 Save public-mode evidence: the outside check's output and record counts. Verify it contains no addresses, IDs or secrets.
- [ ] 5.2 Switch a working public deployment to private mode. Verify the inside check and smoke check pass, and that counts match 5.1.
- [ ] 5.3 Run the outside check again. Verify all six services refuse, or five plus any exception recorded in 1.3.
- [ ] 5.4 Test `web` in a browser from an approved address and another network. Verify it works for the first and is refused for the second.
- [ ] 5.5 Confirm that upload and approval traces still reach Application Insights. Verify both are connected.
- [ ] 5.6 Return to public mode and back to private once. Verify the data is intact both times.
- [ ] 5.7 Make private mode the default. Verify a deployment without the parameter is private.

## 6. Documentation

- [ ] 6.1 Record the actual switch in the runbook: date, durations, problems and fixes. Verify it describes the real run.
- [ ] 6.2 Update ADR 0006, the README and the project-level CLAUDE.md with the private design and its remaining gaps. Verify the gaps listed match the proposal's "Not included" list.

## Workflow follow-up

- Archive after `deploy-platform-to-azure`.
- Finish before Azure access ends. The final teardown is task 9.2 of `deploy-platform-to-azure`.
