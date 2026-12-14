#!/bin/bash
# Creates the demo database and runs the SQL scripts in order. On a database that already exists, it updates it
# instead: it runs the three scripts that are safe to run again (03, 04 and 05), keeping the data and the audit log.
# Runs inside the db-init container.
set -euo pipefail

DB="TradingDemo"

# -C trusts the container's self-signed certificate; -b makes sqlcmd fail on the first SQL error.
run() { /opt/mssql-tools18/bin/sqlcmd -S sqlserver -U sa -P "$SA_PASSWORD" -C -b "$@"; }

exists=$(run -h -1 -W -Q "SET NOCOUNT ON; SELECT COUNT(*) FROM sys.databases WHERE name = N'$DB';" | tr -d '[:space:]')

if [ "$exists" = "1" ]; then
  if [ "${RECREATE:-0}" != "1" ]; then
    echo "Database '$DB' already exists. Updating its procedures and added tables (the data is kept)..."
    echo "Running 03_procedures.sql..."
    run -d "$DB" -i /sql/03_procedures.sql
    echo "Running 04_added_tables.sql..."
    run -d "$DB" -i /sql/04_added_tables.sql
    echo "Running 05_soc.sql..."
    run -d "$DB" -i /sql/05_soc.sql
    echo
    echo "Done. Restart the MCP server to pick up any new tools."
    echo "To delete the database and start again instead:  docker compose run --rm -e RECREATE=1 db-init"
    exit 0
  fi
  echo "RECREATE=1: dropping database '$DB'..."
  run -Q "ALTER DATABASE [$DB] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$DB];"
fi

echo "Creating database '$DB'..."
run -i /sql/00_create_database.sql

echo "Running 01_schema.sql..."
run -d "$DB" -i /sql/01_schema.sql

echo "Running 02_security.sql..."
# sqlcmd fills in $(MCP_READER_PASSWORD) from the container's environment.
run -d "$DB" -i /sql/02_security.sql

echo "Running 03_procedures.sql..."
run -d "$DB" -i /sql/03_procedures.sql

echo "Running 04_added_tables.sql..."
run -d "$DB" -i /sql/04_added_tables.sql

echo "Running 05_soc.sql..."
# sqlcmd fills in $(SOC_READER_PASSWORD) from the container's environment.
run -d "$DB" -i /sql/05_soc.sql

cat <<EOF

Done. Database '$DB' is ready on localhost,1433 with the schema, the read-only mcp_reader user and the stored procedures.

Next, load the data, then start the MCP server (both read their settings from .env):
  dotnet run --project DataGenerator
  dotnet run --project McpServer
EOF
