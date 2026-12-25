# 1. Set up the database

This guide starts SQL Server in Docker, creates the trading database, and loads it with sample data: a fictional bank with clients, accounts, trades and daily share prices. None of it is real. It then shows how the database is locked down, and lets you try it for yourself.

The commands are the same as steps 2 and 3 of the README's [Quick start](../README.md#quick-start). Apart from generating the token, they work unchanged in PowerShell, macOS and Linux. Run them from the repository root, with Docker Desktop running.

## 1. Create your settings

```sh
cp .env.example .env
```

Open `.env` in VS Code (files starting with a dot are hidden in Finder and Explorer) and change all three values:

| Setting | Used for |
|---|---|
| `SA_PASSWORD` | The SQL Server administrator. The DataGenerator uses it to load the data |
| `MCP_READER_PASSWORD` | `mcp_reader`, the locked-down login the MCP server uses |
| `MCP_TOKEN` | The bearer token MCP clients send to the server, 32 characters or more |

Generate the token with one of these commands, and paste the result into `.env` as `MCP_TOKEN`:

Windows (PowerShell):

```powershell
[guid]::NewGuid().ToString('N') + [guid]::NewGuid().ToString('N')
```

macOS / Linux:

```bash
openssl rand -hex 32
```

SQL Server requires passwords of at least 8 characters, with at least three of: uppercase, lowercase, digits and symbols. Avoid the characters listed in `.env.example`. `.env` is ignored by Git, so your passwords never leave your machine.

## 2. Start SQL Server

```sh
docker desktop start
docker compose up -d --wait
```

`docker desktop start` starts Docker Desktop and waits until it's ready. If it's already running, the command does nothing.

This starts SQL Server 2022 in the background as a container called `trading-sqlserver`, listening on port 1433. The first time, it downloads the SQL Server image (over 2 GB on disk), which can take a few minutes. The database files live in a Docker volume, so your data survives restarts. `--wait` returns once SQL Server reports that it's healthy.

You should see `Container trading-sqlserver Healthy`.

## 3. Create the database

```sh
docker compose run --rm db-init
```

`db-init` is a one-off job that runs the four scripts in the `sql` folder, in order:

| Script | Creates |
|---|---|
| `00_create_database.sql` | The empty `TradingDemo` database |
| `01_schema.sql` | The tables and views, including masked columns, the ledger audit table and which clients each caller may see |
| `02_security.sql` | The `mcp_reader` user, denied access to every table, and row-level security |
| `03_procedures.sql` | The stored procedures, and permission for `mcp_reader` to run them |

You should see each script run, then `Done. Database 'TradingDemo' is ready…`.

If the database already exists, `db-init` leaves it alone. To delete it and start again, run `docker compose run --rm -e RECREATE=1 db-init`, then load the data again with `--reset` (step 4). Do this if your database was created before row-level security was added: without the `trading.CallerClient` table, `--reset` fails.

## 4. Load the data

```sh
dotnet run --project DataGenerator
```

The DataGenerator reads `SA_PASSWORD` from `.env`, so it needs no connection string. By default it creates 50 companies, three years of daily prices, 200 clients with one to three accounts each, and a realistic history of trades. Prices follow a random walk with sector-specific growth and volatility, so charts and daily movers look believable.

You should see a row count for each table, then `Done. … open positions across … accounts.`

Some useful options:

```sh
dotnet run --project DataGenerator -- --help
dotnet run --project DataGenerator -- --reset
dotnet run --project DataGenerator -- --reset --end-date=2026-06-30
```

- The first `--` tells `dotnet run` that everything after it belongs to the DataGenerator, not to `dotnet`.
- `--reset` deletes the existing data and loads new data. Without it, the generator refuses to touch a database that already has data.
- The data ends yesterday, so it changes from day to day. `--end-date` makes it repeatable: the same end date always produces exactly the same data.

## The tables

All the tables are in the `trading` schema. Only the main columns are shown here:

```text
┌─────────────────────┐                                 ┌─────────────────────┐     ┌─────────────────────┐
│ Instrument          │                                 │ Client              │     │ AuditLog (ledger)   │
├─────────────────────┤                                 ├─────────────────────┤     ├─────────────────────┤
│ InstrumentId     PK │                                 │ ClientId         PK │     │ AuditId          PK │
│ InstrumentKey       │     ┌─────────────────────┐     │ ClientKey           │     │ OccurredAtUtc       │
│ Ticker              │     │ Trade               │     │ FullName            ├1─┐  │ Source              │
│ Name                │     ├─────────────────────┤     │ Email*              │  │  │ Caller              │
│ Sector              ├1───n┤ TradeId          PK │     │ …                   │  │  │ CallerKey           │
│ …                   │     │ TradeKey            │     └─────────┬───────────┘  │  │ ToolName            │
└─────────┬───────────┘     │ AccountId        FK │               │ 1            │  │ Success             │
          │ 1               │ InstrumentId     FK │               │ n            │  │ …                   │
          │                 │ Side                │     ┌─────────┴───────────┐  │  └─────────────────────┘
          │ n               │ Quantity            │     │ Account             │  │
┌─────────┴───────────┐     │ Price               │     ├─────────────────────┤  │
│ InstrumentPrice     │     │ …                   ├n───1┤ AccountId        PK │  │  ┌─────────────────────┐
├─────────────────────┤     └─────────────────────┘     │ AccountKey          │  │  │ CallerClient (RLS)  │
│ InstrumentId  PK FK │                                 │ ClientId         FK │  │  ├─────────────────────┤
│ PriceDate        PK │                                 │ AccountNumber*      │  │  │ CallerKey        PK │
│ OpenPrice           │                                 │ AccountType         │  └─n┤ ClientId      PK FK │
│ HighPrice           │                                 │ …                   │     └─────────────────────┘
│ LowPrice            │                                 └─────────────────────┘
│ ClosePrice          │                                                             ┌┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┐
│ …                   │                                                             ┆ v_Position          ┆
└─────────────────────┘                                                             └┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┘
                                                                                    ┌┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┐
                                                                                    ┆ v_PositionValuation ┆
                                                                                    └┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┄┘
```

- `1` and `n` mark a one-to-many relationship: one instrument has many prices and many trades, for example.
- `*` marks a masked column.
- Dashed boxes are views. `v_Position` adds up each account's trades into holdings, and `v_PositionValuation` values them at the latest price.
- `AuditLog (ledger)` is a ledger table: rows can be added but never changed or deleted. It isn't linked to the other tables, because it records the tool calls, not the trading data. See **A tamper-evident audit log** below.
- `CallerClient (RLS)` lists which clients each caller may see. RLS stands for row-level security: the database filters `Client`, `Account` and `Trade` so each caller sees only its own clients' rows. See **Row-level security** below.

Every table with an integer `…Id` key also has a random `…Key` GUID. The joins use the integers, and only the GUIDs ever leave the database: see **No internal IDs leave the database** below.

## How the database is locked down

The MCP server connects as `mcp_reader`, and `mcp_reader` can do almost nothing. Each layer grants only what's needed, following the principle of least privilege.

**No access to the tables.** `02_security.sql` denies `mcp_reader` every permission on the tables: no `SELECT`, `INSERT`, `UPDATE` or `DELETE`. Whatever the server code tries, or a model tricked into asking for something it shouldn't, the database refuses.

**Stored procedures are the only way in.** `03_procedures.sql` grants `mcp_reader` one thing: `EXECUTE` on each stored procedure, one by one. We don't grant on the whole `mcp` schema, because then a procedure added there by mistake would be callable straight away. Each procedure returns fixed columns and a limited number of rows, and none of them builds SQL from text. So the procedures are a hard limit on what anyone can ask for.

**Ownership chaining makes it work.** The procedures can read tables that `mcp_reader` can't, because the procedures and the tables have the same owner. SQL Server then skips the permission check on the tables. Dynamic SQL (`EXEC(@sql)`) would break that chain, which is one more reason the procedures don't use it.

**Row-level security.** Each caller sees only its own clients, and their accounts and trades. `trading.CallerClient` lists which clients each caller may see, and a security policy in `02_security.sql` filters the `Client`, `Account` and `Trade` tables with it, for every query. The MCP server tells the database who's calling by setting `caller_key` in the session context of every connection, read-only. Because the filter is on the tables, the stored procedures don't need to remember it, and an account the caller can't see gets the same "Unknown accountKey" error as one that doesn't exist. The data generator gives the `local` token (from `.env`) every client. It gives the `copilot`, `claude` and `inspector` tokens a quarter each, plus a final quarter that all three share. Every Thompson is in the shared quarter, so the examples in these guides work with any token. A caller with no rows sees nothing. Admins (`db_owner`, including `sa`) see everything, so the data can still be loaded.

To try it step by step, see [Row-level security, step by step](#row-level-security-step-by-step) below.

**Masking.** Account numbers and email addresses are masked in the table definitions. `mcp_reader` doesn't have the `UNMASK` permission, so it only ever sees values like `ACCXXXXX149`. That holds even through the stored procedures, because ownership chaining skips the table permission checks but not masking: SQL Server checks whether the caller has `UNMASK`, not the procedure's owner.

On an existing database you don't need to recreate the tables. You can add a mask to a column that's already there:

```sql
ALTER TABLE trading.Account
    ALTER COLUMN AccountNumber ADD MASKED WITH (FUNCTION = 'partial(3,"XXXXX",3)');
```

**No internal IDs leave the database.** Every table has a fast integer primary key for joins, and a random GUID key next to it (`AccountKey`, `ClientKey` and so on). The procedures only return the GUID, and only when another tool needs it: `find_accounts` returns an `AccountKey` because `get_positions` takes one. Sequential numbers would tell anyone with a stolen token how many accounts we have, and let them walk through every one from 1 upwards. A random key gives nothing away. The integration tests fail if a procedure ever returns a column ending in `Id`.

**A tamper-evident audit log.** The MCP server records every tool call in `trading.AuditLog`. It's an append-only ledger table: rows can be added but never changed or deleted, not even by `sa`. SQL Server also keeps a hash chain through every row, and checking it against a saved digest shows whether anything was changed behind its back, such as the data files. What it can't stop is `sa` dropping the whole database and rebuilding it with a doctored history. Only a digest stored somewhere `sa` can't reach detects that, so in Azure we turn on automatic digest storage ([guide 4](110-azure-deployment.md#optional-auditing-and-ledger-digests)).

**The database writes to the audit log too.** If only the server wrote audit rows, someone with the `mcp_reader` password and their own code could skip them. So each read procedure also writes its own row to `trading.AuditLog` before it returns any data, with `Source` set to `procedure`. It records the database user, the caller and role the server set, and the arguments. The procedures refuse to run inside a transaction, because a `ROLLBACK` after the rows came back would remove the row. The server's rows, with `Source` set to `server`, still hold what a procedure's row can't: how many rows came back, how long the call took, whether it succeeded, and calls the server refused before they reached the database. `mcp_reader` can add the server's rows but never a procedure's, so a procedure's row can't be faked.

**Contained users.** `mcp_reader` exists only inside the database, with its own password. That's how Azure SQL Database works, so the same scripts run locally and in Azure.

## See it for yourself

Connect to the database twice, first as `sa` and then as `mcp_reader`, and run the same kind of queries. The easiest way is the [SQL Server (mssql) extension](https://marketplace.visualstudio.com/items?itemName=ms-mssql.mssql) for VS Code. On Windows, SQL Server Management Studio works too. Use these connection details:

| Setting | Value |
|---|---|
| Server | `localhost,1433` |
| Authentication | SQL Login |
| User name and password | `sa` and `SA_PASSWORD`, then `mcp_reader` and `MCP_READER_PASSWORD` |
| Database | `TradingDemo` |
| Trust server certificate | Yes |

**As `sa`**, you can see everything:

```sql
SELECT TOP 5 FullName, Email FROM trading.Client;     -- real email addresses
EXEC mcp.FindAccounts @Name = N'Thompson';            -- full account numbers
DELETE FROM trading.AuditLog;                         -- refused: append-only ledger table
```

**As `mcp_reader`**, you can only run the stored procedures, and they set the limits:

```sql
SELECT TOP 5 FullName, Email FROM trading.Client;     -- refused: no permission on the table
EXEC mcp.FindAccounts @Name = N'Thompson';            -- returns nothing: no caller is set, so no clients
EXEC sp_set_session_context N'caller_key', N'local';  -- act as the local token, as the MCP server does
EXEC mcp.FindAccounts @Name = N'Thompson';            -- works, but account numbers are masked
EXEC mcp.GetTopMovers @Count = 100;                   -- returns at most 20 rows
EXEC mcp.GetPriceHistory @Ticker = N'NOPE';           -- refused: "Unknown ticker..."
DELETE FROM trading.Trade;                            -- refused: no permission on the table
```

Each of those procedure calls left a row in the audit log, with `Source` set to `procedure` and `DatabaseUser` set to `mcp_reader`, even though the MCP server wasn't involved. As `sa`, look at the latest ones:

```sql
SELECT TOP 5 OccurredAtUtc, Source, DatabaseUser, CallerKey, ToolName, Parameters FROM trading.AuditLog ORDER BY AuditId DESC;
```

`mcp_reader` can set any caller it likes, so anyone with its password can choose whose clients to see. The MCP server sets the caller from the token, read-only, so a model can't change it. Keep the `mcp_reader` password as secret as the tokens.

These rules are also checked automatically by the integration tests in `XTests/Integration`.

To use the command line instead, run `sqlcmd` inside the container, replacing the password:

```sh
docker exec -it trading-sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -C -d TradingDemo -U mcp_reader -P "<MCP_READER_PASSWORD>"
```

Type a query, then `GO` on its own line to run it, and `exit` to leave.

### Row-level security, step by step

In this walkthrough you play the part of the MCP server: you tell the database who's calling, then search for clients and see which callers can find them. Use the two connections from above, one as `sa` and one as `mcp_reader`.

**Step 1: as `sa`, find some names to search for.** Run these five queries in the `sa` connection. Row-level security doesn't filter admins, so `sa` can see which clients each token is given in `trading.CallerClient`. (`mcp_reader` can't read that table at all.) Note down a name or two from each of lists 2, 3 and 4. Apart from the Thompsons, the names depend on the generated data, so pick yours from your own results.

1. **Every client the `local` token can see.** `local` is the token from `.env`, and it sees every client, so this lists all of them: 200 with the default settings.

   ```sql
   SELECT c.FullName
   FROM   trading.Client c
   WHERE  EXISTS (SELECT 1 FROM trading.CallerClient cc
                  WHERE  cc.ClientId = c.ClientId AND cc.CallerKey = N'local')
   ORDER BY c.FullName;
   ```

2. **Clients only `claude` can see.** The first condition keeps the clients given to `claude`. The second drops any client whose name `copilot` or `inspector` would also find. `find_accounts` matches any part of a name, so if one of them could see a client called "Ann Leeson", a search for "Ann Lee" would find something. Every name left is one that `claude` finds and the other two don't. You should get about a quarter of the clients:

   ```sql
   SELECT c.FullName
   FROM   trading.Client c
   WHERE  EXISTS (SELECT 1 FROM trading.CallerClient cc
                  WHERE  cc.ClientId = c.ClientId AND cc.CallerKey = N'claude')
     AND  NOT EXISTS (SELECT 1 FROM trading.CallerClient cc
                      JOIN   trading.Client other ON other.ClientId = cc.ClientId
                      WHERE  cc.CallerKey IN (N'copilot', N'inspector')
                        AND  other.FullName LIKE N'%' + c.FullName + N'%')
   ORDER BY c.FullName;
   ```

3. **Clients only `copilot` can see.** The same query with the tokens swapped:

   ```sql
   SELECT c.FullName
   FROM   trading.Client c
   WHERE  EXISTS (SELECT 1 FROM trading.CallerClient cc
                  WHERE  cc.ClientId = c.ClientId AND cc.CallerKey = N'copilot')
     AND  NOT EXISTS (SELECT 1 FROM trading.CallerClient cc
                      JOIN   trading.Client other ON other.ClientId = cc.ClientId
                      WHERE  cc.CallerKey IN (N'claude', N'inspector')
                        AND  other.FullName LIKE N'%' + c.FullName + N'%')
   ORDER BY c.FullName;
   ```

4. **Clients only `inspector` can see.** The same again:

   ```sql
   SELECT c.FullName
   FROM   trading.Client c
   WHERE  EXISTS (SELECT 1 FROM trading.CallerClient cc
                  WHERE  cc.ClientId = c.ClientId AND cc.CallerKey = N'inspector')
     AND  NOT EXISTS (SELECT 1 FROM trading.CallerClient cc
                      JOIN   trading.Client other ON other.ClientId = cc.ClientId
                      WHERE  cc.CallerKey IN (N'claude', N'copilot')
                        AND  other.FullName LIKE N'%' + c.FullName + N'%')
   ORDER BY c.FullName;
   ```

5. **Clients all three named tokens can see.** Each `EXISTS` line checks one token. This list always includes Giovanny and Tessie Thompson, the clients the other guides use:

   ```sql
   SELECT c.FullName
   FROM   trading.Client c
   WHERE  EXISTS (SELECT 1 FROM trading.CallerClient cc WHERE cc.ClientId = c.ClientId AND cc.CallerKey = N'claude')
     AND  EXISTS (SELECT 1 FROM trading.CallerClient cc WHERE cc.ClientId = c.ClientId AND cc.CallerKey = N'copilot')
     AND  EXISTS (SELECT 1 FROM trading.CallerClient cc WHERE cc.ClientId = c.ClientId AND cc.CallerKey = N'inspector')
   ORDER BY c.FullName;
   ```

**Step 2: as `mcp_reader`, search as each token.** Take a name from list 2 and put it in place of `<name from list 2>`. In the `mcp_reader` connection, run these two lines together. The first tells the database who's calling, as the MCP server does on every connection. The second searches, as the `find_accounts` tool does:

```sql
EXEC sp_set_session_context N'caller_key', N'claude';
EXEC mcp.FindAccounts @Name = N'<name from list 2>';     -- finds the client
```

Now change the caller to `copilot` and search again, then do the same for `inspector`. Neither finds anything:

```sql
EXEC sp_set_session_context N'caller_key', N'copilot';
EXEC mcp.FindAccounts @Name = N'<name from list 2>';     -- nothing
```

```sql
EXEC sp_set_session_context N'caller_key', N'inspector';
EXEC mcp.FindAccounts @Name = N'<name from list 2>';     -- nothing
```

Repeat with a name from list 3, then list 4, then list 5. Each time, try all three tokens, and `local` too. This is what you should see:

| Search for | `local` | `claude` | `copilot` | `inspector` |
|---|---|---|---|---|
| A name from list 2 | Found | Found | Nothing | Nothing |
| A name from list 3 | Found | Nothing | Found | Nothing |
| A name from list 4 | Found | Nothing | Nothing | Found |
| `Thompson` (list 5) | Found | Found | Found | Found |

- **Search for the full name, as it's listed.** Part of a name can match someone in another list. Two clients with the same surname can be in different lists, and then a search for just the surname finds one of them with each token.
- **"Nothing" is an empty result, not an error.** To a caller, a client it can't see doesn't exist.
- **Double any apostrophe in SQL.** For a name such as O'Connell, type `N'O''Connell'`. In MCP Inspector or a chat, type it as normal.
- **Only `mcp_reader` can be told who's calling like this.** The MCP server sets the caller from the token, read-only, so a model can't change it. To try the same thing through the server with real tokens, see [Try row-level security](902-run-server-and-inspector.md#try-row-level-security) in guide 2.

## Troubleshooting

- **A command fails in Command Prompt or Git Bash on Windows**, for example with `'cp' is not recognized`: run the commands in PowerShell, the default terminal in Windows Terminal and VS Code.
- **`docker compose` reports `no configuration file provided: not found`:** you're not in the repository folder, so Docker can't find `docker-compose.yml`. Run `cd trading-mcp-dotnet`, then run the command again.
- **Docker Desktop isn't running:** Docker commands fail with `open //./pipe/dockerDesktopLinuxEngine: The system cannot find the file specified` on Windows, or `Cannot connect to the Docker daemon` on macOS and Linux. Run `docker desktop start`, then try again.
- **`docker desktop start` isn't recognised:** it needs Docker Desktop 4.37 or later. Update Docker Desktop, or start it from the Start menu or Applications folder.
- **Port 1433 is already in use** (common on Windows): SQL Server or SQL Server Express is probably installed on your machine. Stop that SQL Server service, then run `docker compose up -d --wait` again.
- **The container is unhealthy:** the usual cause is an `SA_PASSWORD` that's too weak. Check with `docker compose logs sqlserver`.
- **Login failed after changing `SA_PASSWORD`:** the password only applies when the container is first created. Run `docker compose down -v` to delete the database, then start again from step 2.
- **Apple Silicon Macs:** SQL Server only ships x64 images. Docker Desktop runs it under Rosetta automatically; it's a little slower, but nothing needs changing.

The DataGenerator explains most problems itself, for example a wrong password or a container that isn't running.

## Useful Docker commands

```sh
docker compose down       # stop SQL Server and keep the data
docker compose down -v    # stop SQL Server and delete the data
```

Deleting the container alone keeps the data, because it lives in the Docker volume. To start again from scratch, delete the volume too, then repeat steps 2 to 4:

```sh
docker compose down -v
docker compose up -d --wait
docker compose run --rm db-init
dotnet run --project DataGenerator
```

When you've finished with the project, you'll probably want those 2 GB of disk space back. Delete the container and data first, then the SQL Server image:

```sh
docker compose down -v
docker image rm mcr.microsoft.com/mssql/server:2025-latest
```

## Use an existing SQL Server instead

You can use an existing SQL Server 2022 (or later) or Azure SQL Database instead of Docker. Earlier versions won't work, because the audit table is a ledger table.

1. For SQL Server, run `sql/00_create_database.sql` as an administrator connected to `master`. For Azure SQL Database, create an empty database in Azure and skip this script.
2. Connect to `TradingDemo` and run `sql/01_schema.sql`, `sql/02_security.sql` and `sql/03_procedures.sql`, in that order. Run them with sqlcmd, after setting the `MCP_READER_PASSWORD` environment variable to a strong password for `mcp_reader`: `02_security.sql` reads it and stops if it isn't set. Keep the password for the MCP server's connection string. In SSMS, turn on SQLCMD mode (Query menu) and add `:setvar MCP_READER_PASSWORD "<password>"` as the first line instead.
3. Load the data as an administrator. Without Docker there's no `.env` file, so pass the connection string. Keep the single quotes, otherwise your shell can change characters such as `$` in the password:
   ```sh
   dotnet run --project DataGenerator -- 'Server=<server>;Database=TradingDemo;User ID=<admin>;Password=<admin-password>;Encrypt=True'
   ```
   To keep the password out of your shell history, put the connection string in the `TRADING_DB_CONNECTION` environment variable instead and leave it off the command.

Add `TrustServerCertificate=True` only for a local server with a self-signed certificate; never use it for Azure SQL. For Azure firewall and deployment steps, see [Deploy to Azure](110-azure-deployment.md).

Next: [Run the MCP server and test it with MCP Inspector](902-run-server-and-inspector.md).
