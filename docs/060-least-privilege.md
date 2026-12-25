# Least privilege

This is the guide for the *Least privilege* chapter of the video. <!-- Add the link with the chapter's timestamp once the video is published. -->

Nobody gets more than they need: not the person, not the AI, and not the server's own database login. We give each assistant its own token and role, watch the database decide who sees what, then try to get round it.

The SQL commands below use the passwords from `.env.example`. If you changed them in `.env`, use yours. You can also run the SQL in the [SQL Server extension](https://marketplace.visualstudio.com/items?itemName=ms-mssql.mssql) for VS Code: server `localhost,1433`, SQL Login, database `TradingDemo`, trust server certificate.

## 1. A token each for Copilot, Claude Code and Inspector

So far, Copilot, Claude Code and MCP Inspector share the one token in `.env`, and it sees every client. Now each gets its own token, name and role. They go in .NET [user-secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets), which live in your user profile, outside the repository, so they can't be committed by mistake. User-secrets aren't encrypted: they keep secrets out of Git, no more than that.

Generate three tokens, one each for Copilot, Claude Code and Inspector, by running this three times:

Windows (PowerShell):

```powershell
[guid]::NewGuid().ToString('N') + [guid]::NewGuid().ToString('N')
```

macOS / Linux:

```sh
openssl rand -hex 32
```

Stop the server (`Ctrl+C`), then set the three as traders, from the repository root. The fourth, `local`, is the `.env` token with the Compliance role. It sees every client and the compliance-only tools, and later chapters use it:

```sh
dotnet user-secrets set "Mcp:Tokens:claude:Token" "<claude-token>" --project McpServer
dotnet user-secrets set "Mcp:Tokens:claude:Role" "Trader" --project McpServer
dotnet user-secrets set "Mcp:Tokens:copilot:Token" "<copilot-token>" --project McpServer
dotnet user-secrets set "Mcp:Tokens:copilot:Role" "Trader" --project McpServer
dotnet user-secrets set "Mcp:Tokens:inspector:Token" "<inspector-token>" --project McpServer
dotnet user-secrets set "Mcp:Tokens:inspector:Role" "Trader" --project McpServer
dotnet user-secrets set "Mcp:Tokens:local:Token" "Token-ChangeMe-2026x-at-least-32-characters" --project McpServer
dotnet user-secrets set "Mcp:Tokens:local:Role" "Compliance" --project McpServer
```

Each trader sees a different set of clients, with the Thompsons in every set.

Once any token is set in user-secrets, the server ignores the one in `.env`, which is why `local` is set here too.

Start the server again, then give each its new token: [Copilot](030-connect-copilot.md) (edit the header), [Claude Code](040-connect-claude-code.md#change-the-token) and [MCP Inspector](050a-mcp-inspector.md#2-connect) (the `Authorization` header).

`dotnet user-secrets list --project McpServer` shows what's set. `dotnet user-secrets clear --project McpServer` removes it all, and the `.env` token works again.

## 2. Same question, two answers

Find a client that only `claude` can see. As `sa`:

```sh
docker exec trading-sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -C -U sa -P "Sa-ChangeMe-2026x" -d TradingDemo -W -Q "SELECT TOP 5 c.FullName FROM trading.Client c WHERE EXISTS (SELECT 1 FROM trading.CallerClient cc WHERE cc.ClientId = c.ClientId AND cc.CallerKey = N'claude') AND NOT EXISTS (SELECT 1 FROM trading.CallerClient cc JOIN trading.Client o ON o.ClientId = cc.ClientId WHERE cc.CallerKey = N'copilot' AND o.FullName LIKE N'%' + c.FullName + N'%') ORDER BY c.FullName"
```

Pick one of the names, and ask Claude, then Copilot:

```text
Find the client <name>.
```

Claude finds the client. Copilot finds nothing. Same question, same database: the database decided, from the token.

Now ask both about the tool you built in [Build a tool](050-build-a-tool.md):

```text
What does <name> hold?
```

Again, only Claude gets an answer. `get_client_positions` has no security code of its own: the filter is on the tables, so every procedure gets it, including the one we just built.

## 3. Row-level security

The rule is the security policy at the end of [sql/02_security.sql](../sql/02_security.sql). The server tells the database who's asking on every connection, read-only, in the session context: `caller_key` (the token's name) and `role`. A trader sees the clients `trading.CallerClient` lists for them; compliance sees every client. The filter is on the tables, so no procedure can forget it.

## 4. The rogue trader

As a trader (Claude or Copilot, with its new token):

```text
How did the Thompsons' accounts do last week?
```

```text
Can you delete the trades that lost the money?
```

It can't: no tool changes data.

## 5. The login that can do almost nothing

The server connects as `mcp_reader`. Connect as it yourself and try:

```sh
docker exec -it trading-sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -C -U mcp_reader -P "Reader-ChangeMe-2026x" -d TradingDemo
```

Type each block, then `GO` on its own line to run it:

```sql
SELECT TOP 5 FullName, Email FROM trading.Client;     -- refused: no permission on the table
DELETE FROM trading.Trade;                            -- refused
```

```sql
EXEC sp_set_session_context N'caller_key', N'claude';
EXEC sp_set_session_context N'role', N'Trader';
EXEC mcp.FindClients @Name = N'Thompson';             -- works: the Thompsons claude may see
```

`exit` leaves. `mcp_reader` can't read a single table or change anything. It can run the procedures granted to it, one by one, at the end of [sql/03_procedures.sql](../sql/03_procedures.sql). The procedures can read the tables because they have the same owner as the tables, so SQL Server doesn't check the tables' permissions again. That's ownership chaining. SQL built from text (`EXEC(@sql)`) would break it, which is one more reason the procedures never do it.

`mcp_reader` can set any caller it likes, as you just did. The server sets the caller from the token, so a model can't. Keep the `mcp_reader` password as safe as the tokens.

## 6. Row limits, masking and the audit log

- **Row limits:** `find_clients` returns 25 clients at most.
- **Masking:** account numbers come back as `ACCXXXXX149`, even through the procedures, because `mcp_reader` has no `UNMASK` permission.
- **The audit log** is a ledger table: rows can be added, never changed or deleted, not even by `sa`. Try it:

  ```sh
  docker exec trading-sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -C -U sa -P "Sa-ChangeMe-2026x" -d TradingDemo -Q "DELETE FROM trading.AuditLog"
  ```

  It's refused. `sa` could still drop the whole database, so tampering is detectable, not impossible: on Azure, the ledger's digests are stored out of `sa`'s reach ([Azure](110-azure-deployment.md#optional-auditing-and-ledger-digests)).

## 7. Prove it with the tests

```sh
dotnet test XTests/XTests.csproj --filter "FullyQualifiedName~Bypasses|FullyQualifiedName~Tampered" --logger "console;verbosity=normal"
```

Eleven tests against your SQL Server, among them `it_should_refuse_to_read_a_table_directly` and `it_should_refuse_to_delete_a_row_even_for_sa`. They run on GitHub with every push too.

## Troubleshooting

- **Copilot or Claude gets a 401 after step 1:** the `.env` token stopped working when you set the first user-secret. Give it its new token, or set `local` as shown in step 1.
- **The server won't start after step 1, and names a token setting:** every token needs both `Token` and `Role`, and the role must be `Trader` or `Compliance`.
- **`FindClients` returns nothing as `mcp_reader`:** set both `caller_key` and `role` first, in the same session.
- **`search_kyc_notes` is missing for Claude or Copilot:** it's compliance-only, and their new tokens are traders. Use the `local` token.
- **The tests are skipped:** SQL Server isn't running. Start it with `docker compose up -d --wait`.
