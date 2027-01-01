# Runbook: PETRA on Azure

How to set up, deploy, tear down and migrate to the Azure platform defined in
[`deploy/bicep/platform/`](../../deploy/bicep/platform/main.bicep). Run every
command from the repository root, in `bash` or `zsh`, logged in with `az login`
as the subscription's owner.

> **Status, 2027-01-01:** setup, deployment and teardown have been run on Azure;
> see the [deployment record](#6-record-of-deployments). The data migration has
> not, so its [record](#5-record-of-the-migration) is still empty.

Common settings used below:

```bash
RG=rg-petra-platform
instance=$(az group show --name $RG --query tags.instance --output tsv)
```

## 1. First-time setup

Do this once, **before pushing the pipeline stages that use it**: Azure
Pipelines rejects the whole pipeline, including pull request builds, if it names
a service connection that doesn't exist.

**1. Register the resource providers.** A provider that is already registered is
left as it is.

```bash
for p in App OperationalInsights Insights Sql DocumentDB Storage EventHub Cache KeyVault ManagedIdentity Consumption; do
  az provider register --namespace Microsoft.$p
done
az provider list --query "[?registrationState=='Registering'].namespace" --output tsv   # repeat until empty
```

**2. Run the bootstrap.** It creates two resource groups and the pipeline's two
identities. On a re-run the first line keeps the current name suffix.

```bash
instance=$(az group show --name rg-petra-platform --query tags.instance --output tsv 2>/dev/null || true)
instance=${instance:-$(openssl rand -hex 3)}
az deployment sub what-if --location francecentral --template-file deploy/bicep/bootstrap/main.bicep --parameters instance=$instance
az deployment sub create  --location francecentral --template-file deploy/bicep/bootstrap/main.bicep --parameters instance=$instance
```

**3. Create two service connections** in Azure DevOps: Project settings →
Service connections → New → Azure Resource Manager → identity type **Managed
identity**. Azure DevOps adds the federated credential to the identity itself.

| Connection name | Managed identity (in `rg-petra-deploy`) | Resource group scope |
|---|---|---|
| `petra-azure-whatif` | `id-petra-whatif` | `rg-petra-platform` |
| `petra-azure-deploy` | `id-petra-deploy` | `rg-petra-platform` |

Leave "Grant access permission to all pipelines" off, and allow the PETRA
pipeline under each connection's Security page.

Azure DevOps also makes each identity a **Contributor** on the scope you choose.
Take that away from `id-petra-whatif`, which pull requests can use and which must
only read:

```bash
WHATIF=$(az identity show --name id-petra-whatif --resource-group rg-petra-deploy --query principalId --output tsv)
az role assignment list --resource-group rg-petra-platform \
  --query "[?principalId=='$WHATIF' && roleDefinitionName=='Contributor'].id" --output tsv |
  xargs -I{} az role assignment delete --ids {}
az role assignment list --resource-group rg-petra-platform \
  --query "[?principalId=='$WHATIF'].roleDefinitionName" --output tsv   # expected: Reader, PETRA deployment what-if
```

Check again if you ever edit or recreate the connection.

**4. Limit the deploy connection to `master`.** On `petra-azure-deploy`: ⋮ →
Approvals and checks → Branch control → allowed branches `refs/heads/master`.
Pull requests can edit the pipeline, so this check is what stops them deploying.

**5. Create the environment.** Pipelines → Environments → New → `petra-azure`,
no resources. Then ⋮ → Approvals and checks → Approvals: yourself as approver,
timeout 4 hours. Add the same branch control check.

**6. Keep credentials away from forks.** Pipeline → Edit → Triggers → Pull
request validation: "Make secrets available to builds of forks" must be **off**.

**7. Add secret pipeline variables** (Pipeline → Edit → Variables, lock icon on):

| Variable | Value |
|---|---|
| `PETRA_ALLOWED_IP` | Your public address: `curl -4 -s https://api.ipify.org` |
| `PETRA_BUDGET_EMAIL` | Where budget alerts go |
| `GEMINI_API_KEY` | Already set for the evaluation gate |

**8. Make the `ghcr.io` packages public.** This can't be undone. For each of the
eight packages: github.com → Packages → package → Package settings → Change
visibility. Then check that each can be pulled without a login:

```bash
TAG=$(git rev-parse origin/master)   # a commit whose pipeline run has finished
for i in ingestion-api:$TAG ingestion-api:migrate-$TAG operations-api:$TAG mcp:$TAG corebanking-mock:$TAG \
         processing-functions:$TAG agent:$TAG web:$TAG compliance-reviewer:$TAG; do
  DOCKER_CONFIG=$(mktemp -d) docker manifest inspect ghcr.io/abdulmueezemiola/$i >/dev/null && echo "ok $i"
done
```

**9. Check the limits hold.** In a throwaway pipeline run on a branch, using
`AzureCLI@2`:

| Connection | Command | Expected |
|---|---|---|
| `petra-azure-whatif` | `az group show --name rg-petra-platform` | Succeeds |
| `petra-azure-whatif` | `az identity create --name probe --resource-group rg-petra-platform` | `AuthorizationFailed` |
| `petra-azure-deploy` | anything | Stopped by the branch check |

## 2. Deploying

Push to `master`. After the images are published, `WhatIfAzure` lists the
changes and `DeployAzure` waits for approval. Read the preview, then approve.
The four steps are infrastructure, migrations and grants, apps, and a smoke
check that sends one payment through the whole flow.

- **Web address:** printed by step 3 and only reachable from `PETRA_ALLOWED_IP`.
  If your address changes, update the variable and deploy again.
- **`capacity` or `SkuNotAvailable` errors:** delete any half-made environment
  with `az containerapp env delete --name cae-petra-public --resource-group $RG`,
  because only one is allowed. Then change `location` in `demo.bicepparam` to the
  next region listed in `main.bicep`.
- **Free SQL offer refused:** set `sqlSize` to `small` in `demo.bicepparam`.
- **Budget refused:** add `param enableBudget = false` and check costs by hand
  (section 3).
- **`RATE LIMITED` from the smoke check:** the Gemini quota is used up. The
  deployment is fine; start the check again later with
  `az containerapp job start --name smoke --resource-group $RG`.

### Finding a payment's trace

Portal → the Application Insights resource → Logs. Set the time range above the
query to cover the run. First find the trace's ID:

```kusto
requests
| project timestamp, cloud_RoleName, name, operation_Id
| order by timestamp desc
```

Then show everything in that trace:

```kusto
union requests, dependencies
| where operation_Id == "<the ID>"
| project timestamp, cloud_RoleName, name, duration
| order by timestamp asc
```

An upload and its approval are two separate traces. Transaction search shows the
same ID as a timeline. In the Log Analytics workspace the names differ:
`AppRequests`, `AppDependencies`, `OperationId`, `AppRoleName`, `DurationMs`.

## 3. Teardown and cost

Tear down after every session. The budget only sends email, and can lag by a
day; it doesn't stop spending.

```bash
deploy/scripts/teardown-azure.sh
```

Allow at least 20 minutes: that is how long the Container Apps environment took.
It lists what it will delete and asks you to type the group's name. It then
waits until the group is empty and sets a new name suffix, so you can deploy
again at once. The signing vault and pipeline identities are in other groups.

**Check it worked, and what has been spent:**

```bash
az resource list --resource-group $RG --output table        # expected: nothing
az group show --name rg-petra-signing --query name          # expected: still there
az identity list --resource-group rg-petra-deploy --query '[].name'   # expected: both identities
```

Portal → Subscriptions → your subscription → Cost analysis → the **Resource
groups** view, then look for `rg-petra-platform`. Opening it from the
subscription matters: Cost Management on its own can open on the billing account.
Costs can take a day or more to appear, so check again the next day. For the
remaining credit: portal → Education → Overview.

## 4. Moving the data from kind

Uploads stop during the move. SQL, the audit events and the archived files are
copied. Kafka and Redis aren't: drained topics hold nothing needed, and the
exception queue is rebuilt from SQL.

> **Never delete or scale down kind's `sqlserver`, `cosmos`, `azurite`, `kafka`
> or `redis`.** Their storage is deleted along with the pod, and it is the only
> way back. "Stopping kind" here means scaling down the apps only.

Before you start: `brew install sqlcmd`,
`dotnet tool install --global microsoft.sqlpackage`, and:

```bash
K="kubectl --context kind-petra --namespace petra"     # in zsh, run: setopt sh_word_split
python3 -m venv /tmp/petra-migrate && /tmp/petra-migrate/bin/pip install -r deploy/scripts/migrate-data/requirements.txt
KIND_SQL_PASSWORD=$($K get secret petra-sql-secret -o jsonpath='{.data.MSSQL_SA_PASSWORD}' | base64 -d)
$K port-forward svc/sqlserver 11433:1433 &
$K port-forward svc/cosmos 38081:8081 &
$K port-forward svc/azurite 30000:10000 &
kind_sql () { sqlcmd -S localhost,11433 -U sa -P "$KIND_SQL_PASSWORD" -C -b -d Petra "$@"; }
azure_sql () { sqlcmd -S sql-petra-$instance.database.windows.net -d Petra -b --authentication-method ActiveDirectoryAzCli "$@"; }
```

The count comparison, saved to a file because both sides need it:

```bash
cat > /tmp/counts.sql <<'SQL'
SET NOCOUNT ON;
SELECT t.name, SUM(p.rows) AS [rows] FROM sys.tables t
JOIN sys.partitions p ON p.object_id = t.object_id AND p.index_id IN (0, 1)
GROUP BY t.name ORDER BY t.name;
SQL
```

### Steps

| # | Do | Expect |
|---|---|---|
| 1 | Prepare an empty target: run the pipeline by hand with **Azure: deploy infrastructure only** ticked, and approve it | Run succeeds after step 1/4 |
| 2 | Stop Argo CD from undoing the next steps: `for a in petra petra-assistant; do kubectl --context kind-petra -n argocd patch application $a --type merge -p '{"spec":{"syncPolicy":{"automated":null}}}'; done` | `patched`, twice |
| 3 | Stop uploads: `$K scale deploy/web deploy/ingestion-api --replicas=0` | See the outbox note below |
| 4 | List payments with an undecided approval: `kind_sql -Q "SELECT ExceptionId, RequestedBy FROM ApprovalRequests WHERE Status = 'Pending'"` | Decide each one, or write its ID down and start its triage again on Azure |
| 5 | Check the outbox is empty: `kind_sql -Q "SELECT COUNT(*) FROM Outbox WHERE PublishedAt IS NULL"` | `0`. Otherwise wait; don't go on |
| 6 | Check consumers have caught up: `$K exec deploy/kafka -- /opt/kafka/bin/kafka-consumer-groups.sh --bootstrap-server localhost:9092 --describe --all-groups` | `LAG` is `0` on every row. Otherwise wait; don't go on |
| 7 | Stop the other apps: `$K scale deploy/operations-api deploy/processing-functions deploy/mcp deploy/petra-assistant deploy/compliance-reviewer deploy/corebanking-mock --replicas=0` | Only the data pods are left: `$K get pods` |
| 8 | Record the counts: `kind_sql -i /tmp/counts.sql \| tee /tmp/kind-counts.txt` | One row per table |
| 9 | Give yourself temporary access (below) | Each command succeeds |
| 10 | Export: `sqlpackage /Action:Export /TargetFile:/tmp/petra.bacpac /SourceConnectionString:"Server=localhost,11433;Database=Petra;User Id=sa;Password=$KIND_SQL_PASSWORD;TrustServerCertificate=True"` | `Successfully exported database` |
| 11 | Import: `sqlpackage /Action:Import /SourceFile:/tmp/petra.bacpac /TargetConnectionString:"Server=sql-petra-$instance.database.windows.net;Database=Petra;Authentication=Active Directory Default"` | `Successfully imported database` |
| 12 | Copy audit events (below) | Source and target counts are equal |
| 13 | Copy archived files (below) | Source and target counts are equal |
| 14 | Point file addresses at Azure: `azure_sql -v BlobBase="https://stpetra$instance.blob.core.windows.net" -i deploy/scripts/migrate-data/rewrite-blob-uris.sql` | `NotRewritten` is `0` |
| 15 | Compare: `azure_sql -i /tmp/counts.sql \| diff /tmp/kind-counts.txt -` | No output |
| 16 | Remove your access (below) | Each command succeeds |
| 17 | Run the pipeline again **without** the infrastructure-only option, and approve it | Migrations find nothing to apply; the smoke check passes |
| 18 | Open the web app, find an exception raised on kind, and open it | Its details and full timeline show |

**Outbox note:** `Petra.Operations.Api` publishes the outbox too, so it drains
with the Ingestion API stopped. That is why step 7 comes after steps 5 and 6.

**Step 17 opens Azure for new data.** The smoke check itself adds one payment.

**Step 9, temporary access.** The first command replaces the SQL administrator,
and the third opens the firewall to your address. The next deployment puts both
back. It doesn't remove the two data roles, which step 16 does.

```bash
ME=$(az ad signed-in-user show --query id --output tsv)
az sql server ad-admin create --resource-group $RG --server-name sql-petra-$instance --display-name temporary-admin --object-id $ME
MY_IP=$(curl -4 -s https://api.ipify.org)
az sql server firewall-rule update --resource-group $RG --server sql-petra-$instance --name temporary-admin --start-ip-address $MY_IP --end-ip-address $MY_IP
az cosmosdb sql role assignment create --resource-group $RG --account-name cosmos-petra-$instance --scope / --principal-id $ME --role-definition-id 00000000-0000-0000-0000-000000000002
az role assignment create --role "Storage Blob Data Contributor" --assignee-object-id $ME --assignee-principal-type User \
  --scope $(az storage account show --resource-group $RG --name stpetra$instance --query id --output tsv)
```

A new role can take a few minutes to work; retry a `403`.

**Steps 12 and 13, the copies.** Both can be run again if interrupted.

```bash
export SOURCE_COSMOS_ENDPOINT=https://localhost:38081
export SOURCE_COSMOS_KEY=$($K get secret petra-cosmos-secret -o jsonpath='{.data.Cosmos__Key}' | base64 -d)
export TARGET_COSMOS_ENDPOINT=https://cosmos-petra-$instance.documents.azure.com:443/
/tmp/petra-migrate/bin/python deploy/scripts/migrate-data/copy_audit_events.py

export SOURCE_BLOB_CONNECTION_STRING=$($K get secret petra-blob-secret -o jsonpath='{.data.BlobStorage__ConnectionString}' | base64 -d | sed 's|http://azurite:10000|http://localhost:30000|')
export TARGET_BLOB_SERVICE_URI=https://stpetra$instance.blob.core.windows.net
/tmp/petra-migrate/bin/python deploy/scripts/migrate-data/copy_files.py
```

**Step 16, remove the data roles:**

```bash
az cosmosdb sql role assignment list --resource-group $RG --account-name cosmos-petra-$instance --query "[?principalId=='$ME'].id" --output tsv |
  xargs -I{} az cosmosdb sql role assignment delete --resource-group $RG --account-name cosmos-petra-$instance --role-assignment-id {} --yes
az role assignment delete --assignee $ME --role "Storage Blob Data Contributor" \
  --scope $(az storage account show --resource-group $RG --name stpetra$instance --query id --output tsv)
```

After step 17, confirm the deployment closed the other two:

```bash
az sql server ad-admin list --resource-group $RG --server-name sql-petra-$instance --query '[].login'   # expected: id-petra-migrate
az sql server firewall-rule show --resource-group $RG --server sql-petra-$instance --name temporary-admin --query startIpAddress   # expected: 0.0.0.0
```

### Going back to kind

**Before anyone uploads to Azure:** kind still has all its data. Turn automatic
sync back on, and Argo CD restarts the apps:

```bash
for a in petra petra-assistant; do
  kubectl --context kind-petra -n argocd patch application $a --type merge -p '{"spec":{"syncPolicy":{"automated":{"prune":true,"selfHeal":true}}}}'
done
$K get pods          # expected: every pod Running
```

If the apps stay at zero, scale the deployments from steps 3 and 7 back to one.
Then compare `kind_sql -i /tmp/counts.sql` with `/tmp/kind-counts.txt`.

> **Point of no return.** Once Azure accepts a real upload, going back to kind
> loses everything created on Azure since the move. Finish steps 15 and 18 first.

## 5. Record of the migration

*Not run yet.* Fill in from the real run: date, duration of each step, both sets
of counts, access checks, trace queries, and any problems with their fixes.

## 6. Record of deployments

### 2027-01-01, `francecentral`

| Attempt | Result |
|---|---|
| 1 | Failed creating the infrastructure: the environment came up in Express mode, which doesn't support jobs |
| 2 | Infrastructure, migrations, grants and apps succeeded. The smoke check failed at step 8 of 8 |
| 3 | Passed, smoke check 8 of 8 |

Infrastructure took about 8 minutes, most of it Managed Redis. The migrations
and grants took 82 seconds. The free SQL offer and the budget were both accepted.

**Problems and fixes:**

- **Express environment** (`ExpressEnvironmentResourceNotSupported`). The
  template now asks for `WorkloadProfiles`. An existing environment has to be
  deleted and recreated to change mode.
- **Audit timeline missing its last event.** `processing-functions` kept
  restarting because clustered Redis refused a transaction across two slots. The
  two queue keys now share one.
- **Gemini quota used up.** This stopped images from being published, so the
  successful runs had the evaluation gate switched off (`evalGate=false`).
- **Teardown failed on a name with spaces**, an action group that Azure adds
  itself. Fixed in the script.

- **The preview identity could change Azure.** Azure DevOps had made
  `id-petra-whatif` a Contributor. The role was removed the same day, and a
  check showed only its two intended roles left.

**Traces:** one connected trace for the upload (`ingestion-api`,
`processing-functions`, `corebanking-mock`) and one for the approval
(`operations-api`, `processing-functions`, the assistant).

**Browser check:** the owner ran the full flow through the web app from the
approved address, starting with an upload. From another network, the app was
refused.

**Rejected run:** a later run was rejected at the approval step. Nothing was
deployed, the group stayed empty, and the kind update still ran.

**Teardown:** the group ended empty, with a new name suffix set. The signing
group and both pipeline identities remained.

**Not checked yet:** the access rules for SQL and Key Vault, and deploying again straight after a teardown.
