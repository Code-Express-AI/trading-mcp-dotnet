# 2. Run the MCP server and test it with MCP Inspector

This guide starts the MCP server, then uses MCP Inspector to look at the server the way a model sees it: the tools, their descriptions, and the results and errors that come back.

Complete [guide 1](901-docker-database.md) first. The commands work unchanged in PowerShell, macOS and Linux unless both versions are shown. Run them from the repository root.

## 1. Run the server

```sh
dotnet run --project McpServer
```

When running locally (the Development environment), the server reads its settings from `.env`: it builds the database connection string from `MCP_READER_PASSWORD` and accepts `MCP_TOKEN` as a bearer token. It listens on `http://localhost:5080` and runs in the foreground, so keep this terminal open.

You should see:

```
Using settings from …/.env
Database check passed.
Now listening on: http://localhost:5080
```

If the database check fails, the warning says why, for example a wrong password or a stopped container. The server still starts, but tool calls will fail until it's fixed. If a required setting is missing, the server prints one line saying what to set, and exits.

To check the server is up, open [http://localhost:5080/health](http://localhost:5080/health) in a browser. It returns `{"status":"ok"}`. This only proves the server is running; the database check above covers the database.

Test the tools with [MCP Inspector](050a-mcp-inspector.md).

## 3. Check the audit log

Every tool call, including rejected ones, is written to `trading.AuditLog`: who called, which tool, the arguments, how long it took and whether it succeeded. To see the latest calls, replace `<SA_PASSWORD>` with the value from `.env`:

```sh
docker exec trading-sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -C -U sa -P "<SA_PASSWORD>" -d TradingDemo -W -Q "SELECT TOP 5 OccurredAtUtc, Caller, ToolName, Success, Error FROM trading.AuditLog ORDER BY AuditId DESC"
```

The stored procedures also write their own row for each call, whoever runs them, so most tool calls show up twice. The `Source` column says which wrote the row: `server` or `procedure`. To see both:

```sh
docker exec trading-sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -C -U sa -P "<SA_PASSWORD>" -d TradingDemo -W -Q "SELECT TOP 10 OccurredAtUtc, Source, Caller, ToolName, Success FROM trading.AuditLog ORDER BY AuditId DESC"
```

A lone `procedure` row with no caller is the server's startup check, logged each time the server starts. You can also query it from the VS Code SQL Server extension, as in [guide 1](901-docker-database.md#see-it-for-yourself). The rejected calls show `Invalid arguments: …` in the `Error` column. Calls that the server's own argument checks rejected never reached a procedure, so they only have a `server` row. These rows can never be changed or deleted, not even by `sa`: see [how the database is locked down](901-docker-database.md#how-the-database-is-locked-down).

## Configure the server with user-secrets

Reading `.env` is a convenience for the local walkthrough, and it only happens in Development. The standard way to give a .NET app its secrets during development is [user-secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets): they're stored in your user profile, outside the repository. Anything set there takes priority over `.env`.

Use user-secrets to point the server at a different database, or to give each client its own token, so the audit log shows which client made each call. The token's name also decides which clients it can see, through [row-level security](901-docker-database.md#how-the-database-is-locked-down): `local` sees every client, `copilot`, `claude` and `inspector` each see their own quarter plus a quarter they share, and any other name sees none. First generate a token.

Windows (PowerShell):

```powershell
[guid]::NewGuid().ToString('N') + [guid]::NewGuid().ToString('N')
```

macOS / Linux:

```bash
openssl rand -hex 32
```

Then set it, and optionally a connection string:

```sh
dotnet user-secrets set "Mcp:Tokens:local" "<token>" --project McpServer
dotnet user-secrets set "ConnectionStrings:Trading" "Server=localhost,1433;Database=TradingDemo;User ID=mcp_reader;Password=<MCP_READER_PASSWORD>;Encrypt=True;TrustServerCertificate=True;Connect Timeout=5" --project McpServer
dotnet user-secrets list --project McpServer
```

Once any token is set in user-secrets, `MCP_TOKEN` in `.env` is no longer accepted. To go back to `.env`, run `dotnet user-secrets clear --project McpServer`. In production, the same settings come from App Service configuration instead: see [guide 4](100-azure-deployment.md).

### Try row-level security

This repeats [Row-level security, step by step](901-docker-database.md#row-level-security-step-by-step) from guide 1, but through the MCP server with a real token for each caller. Do step 1 of that walkthrough first, so you have names to search for.

**1. Generate three tokens,** one each for `claude`, `copilot` and `inspector`, with the command at the top of this section.

**2. Set all four tokens.** Stop the server with Ctrl+C. Once any token is set in user-secrets, `MCP_TOKEN` in `.env` stops working, so set `local` to the same value as `MCP_TOKEN`. That keeps Copilot and Claude Code working as before:

```sh
dotnet user-secrets set "Mcp:Tokens:local" "<MCP_TOKEN from .env>" --project McpServer
dotnet user-secrets set "Mcp:Tokens:claude" "<claude-token>" --project McpServer
dotnet user-secrets set "Mcp:Tokens:copilot" "<copilot-token>" --project McpServer
dotnet user-secrets set "Mcp:Tokens:inspector" "<inspector-token>" --project McpServer
dotnet run --project McpServer
```

**3. Search for a `claude`-only name with each token.** Take a name from list 2 of guide 1's step 1, and put it in place of `<name from list 2>`. In a second terminal, run these three commands. The first finds the client; the other two return an empty list:

```sh
npx @modelcontextprotocol/inspector --cli http://localhost:5080/mcp --header "Authorization: Bearer <claude-token>" --method tools/call --tool-name find_accounts --tool-arg "name=<name from list 2>"
npx @modelcontextprotocol/inspector --cli http://localhost:5080/mcp --header "Authorization: Bearer <copilot-token>" --method tools/call --tool-name find_accounts --tool-arg "name=<name from list 2>"
npx @modelcontextprotocol/inspector --cli http://localhost:5080/mcp --header "Authorization: Bearer <inspector-token>" --method tools/call --tool-name find_accounts --tool-arg "name=<name from list 2>"
```

**4. Repeat with the other lists.** Change the name in all three commands and run them again: first a name from list 3 (`copilot` only), then one from list 4 (`inspector` only), then `Thompson`, which all three find. The results should match the table in [guide 1](901-docker-database.md#row-level-security-step-by-step). The `local` token finds all of them.

**5. Try an account that isn't yours.** Copy an `accountKey` from the `claude` search, then call `get_positions` with it using the `copilot` token. The answer is "Unknown accountKey", the same as for a key that doesn't exist, so it doesn't confirm that the account is there:

```sh
npx @modelcontextprotocol/inspector --cli http://localhost:5080/mcp --header "Authorization: Bearer <copilot-token>" --method tools/call --tool-name get_positions --tool-arg accountKey=<accountKey>
```

To go back to the `.env` token only, run `dotnet user-secrets clear --project McpServer` and restart the server.

## Troubleshooting

- **"No bearer tokens are set":** `MCP_TOKEN` is missing from `.env`. Generate one as shown in [guide 1](901-docker-database.md#1-create-your-settings).
- **Port 5080 is in use:** run `dotnet run --project McpServer --urls http://localhost:5081`, and use that port in Inspector and VS Code.

Next: [Connect GitHub Copilot](030-connect-copilot.md).
