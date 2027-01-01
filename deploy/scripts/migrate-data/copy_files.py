"""Copies every archived payment file from one storage account to another.

Safe to run again: a file's name is its content's hash, so a repeat overwrites
it with the same bytes. See docs/runbooks/migration-to-azure.md.

Environment:
  SOURCE_BLOB_CONNECTION_STRING
  TARGET_BLOB_SERVICE_URI          uses your `az login`
  TARGET_BLOB_CONNECTION_STRING    instead of the URI, only for Azurite
"""

import os

from azure.identity import AzureCliCredential
from azure.storage.blob import BlobServiceClient

CONTAINER = "payment-files"


def main():
    source = BlobServiceClient.from_connection_string(os.environ["SOURCE_BLOB_CONNECTION_STRING"])
    if connection_string := os.environ.get("TARGET_BLOB_CONNECTION_STRING"):
        target = BlobServiceClient.from_connection_string(connection_string)
    else:
        target = BlobServiceClient(os.environ["TARGET_BLOB_SERVICE_URI"], AzureCliCredential())

    source_files, target_files = (c.get_container_client(CONTAINER) for c in (source, target))
    copied = 0
    for name in source_files.list_blob_names():
        target_files.upload_blob(name, source_files.download_blob(name).readall(), overwrite=True)
        copied += 1

    source_names, target_names = (set(c.list_blob_names()) for c in (source_files, target_files))
    print(f"Copied {copied} files. Source: {len(source_names)}, target: {len(target_names)}.")
    if source_names != target_names:
        raise SystemExit("File lists differ.")


if __name__ == "__main__":
    main()
