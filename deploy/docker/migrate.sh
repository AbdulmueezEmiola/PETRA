#!/bin/sh
# Entrypoint of the migration image: the schema, then each identity's access to it.
set -e
dotnet ef database update \
  --project src/Petra.Infrastructure/Petra.Infrastructure.csproj \
  --startup-project src/Petra.Ingestion.Api/Petra.Ingestion.Api.csproj
dotnet /app/db-grants/Petra.DbGrants.dll
