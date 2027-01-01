"""Copies every audit event from one Cosmos account to another.

Safe to run again: events are upserted under their own ID, so a repeat
overwrites the same documents. See docs/runbooks/migration-to-azure.md.

Environment:
  SOURCE_COSMOS_ENDPOINT, SOURCE_COSMOS_KEY
  TARGET_COSMOS_ENDPOINT
  TARGET_COSMOS_KEY       only for an emulator; otherwise your `az login` is used
"""

import os
from urllib.parse import urlparse

from azure.cosmos import CosmosClient
from azure.identity import AzureCliCredential

SYSTEM_PROPERTIES = {"_rid", "_self", "_etag", "_attachments", "_ts"}


def audit_container(prefix):
    endpoint = os.environ[f"{prefix}_COSMOS_ENDPOINT"]
    options = {}
    if urlparse(endpoint).hostname in ("localhost", "127.0.0.1"):
        # The emulator: a self-signed certificate, and it advertises an address
        # that is wrong through a port-forward.
        options = {"connection_verify": False, "enable_endpoint_discovery": False}
    credential = os.environ.get(f"{prefix}_COSMOS_KEY") or AzureCliCredential()
    client = CosmosClient(endpoint, credential, **options)
    return client.get_database_client("petra").get_container_client("audit")


def count(container):
    return next(iter(container.query_items("SELECT VALUE COUNT(1) FROM c", enable_cross_partition_query=True)))


def main():
    source, target = audit_container("SOURCE"), audit_container("TARGET")
    copied = 0
    for document in source.read_all_items():
        target.upsert_item({k: v for k, v in document.items() if k not in SYSTEM_PROPERTIES})
        copied += 1
    source_count, target_count = count(source), count(target)
    print(f"Copied {copied} audit events. Source: {source_count}, target: {target_count}.")
    if source_count != target_count:
        raise SystemExit("Counts differ.")


if __name__ == "__main__":
    main()
