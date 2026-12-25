# Build a tool with a skill

This is the guide for the *Build a tool* chapter of the video. <!-- Add the link with the chapter's timestamp once the video is published. -->

We add one tool, `get_client_positions`: every holding in every account of one client, in one call. Today, "What does Giovanny Thompson hold?" takes four calls: `find_clients`, `get_accounts`, then `get_positions` for each of the two accounts. With the new tool it takes two, however many accounts the client has: `find_clients`, then `get_client_positions`.

The new tool takes the `clientKey` that `find_clients` returns, not a name. Two clients can share a name, and a trader never wants their holdings added together.

Stuck? The finished version is at the [end](#if-you-get-stuck).

## 1. Ask the question first

In Copilot Chat's Agent mode ([connect Copilot](030-connect-copilot.md) first if you haven't):

```text
What does Giovanny Thompson hold?
```

Count the tool calls, so you can compare at the end.

## 2. Build it

The skill is [skills/add-a-trading-tool.md](../skills/add-a-trading-tool.md), in plain English. Copilot and Claude Code both load it when you ask them to use it, so there's nothing to install.

1. Open the repository folder in VS Code, and Copilot Chat in **Agent** mode.
2. Ask:

   ```text
   Use the add-a-trading-tool skill to add a new tool called get_client_positions. This is a performance enhancement.
   The new tool should take a clientKey and return every holding in every account of that client, in one call.
   ```

3. It shows its plan first, and waits. Read it, then tell it to go ahead.
4. It writes the stored procedure, the grant, the C# tool and the tests, then runs them. Allow the commands when it asks.

To use Claude Code instead, start `claude` in the repository folder and ask the same thing.

### Review it

The AI wrote the code and the tests, so they can share a mistake. Read them. Four questions, each answered in one place:

| Ask | Look at |
|---|---|
| What can it return? | The procedure's columns in `sql/03_procedures.sql`: no internal IDs, nothing personal the question doesn't need |
| How much? | A `TOP` on the holdings. One client has at most about 50 |
| Who may run it? | One line at the end of `03_procedures.sql`: `GRANT EXECUTE ON mcp.GetClientPositions TO mcp_reader` |
| What does it accept? | The C# tool in `McpServer/Tools/TradingTools.cs`: a `clientKey` that must be a GUID, checked as `accountKey` is |

Also check that a `clientKey` for a client the caller can't see gets the same error as one that doesn't exist, as in `mcp.GetAccounts`.

### What if somebody types `%%`?

In a SQL `LIKE`, a percent sign matches anything. This is the search without escaping, run as `sa`. If you changed `SA_PASSWORD` in `.env`, use yours:

```sh
docker exec trading-sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -C -U sa -P "Sa-ChangeMe-2026x" -d TradingDemo -Q "SELECT COUNT(*) FROM trading.Client WHERE FullName LIKE '%' + N'%%' + '%'"
```

It counts every client in the bank: 200. The fix is `@Pattern` in `mcp.FindClients`, in [sql/03_procedures.sql](../sql/03_procedures.sql), and the skill asks for the same in every `LIKE` search.

## 3. Load it

Stop the server (`Ctrl+C`), then:

```sh
docker compose run --rm db-init
dotnet run --project McpServer
```

`db-init` adds the new procedure and its grant. Your data and audit log stay.

## 4. Test it with MCP Inspector

[Connect MCP Inspector](050a-mcp-inspector.md), list the tools, and check `get_client_positions` is there with its description: that's what the model reads. Then call it:

| Call | What comes back |
|---|---|
| `find_clients` with `name` = `Giovanny Thompson` | The client, with a `clientKey`. Copy it |
| `get_client_positions` with that `clientKey` | Every holding in Giovanny Thompson's accounts |
| `get_client_positions` with `clientKey` = `T` | An error: it isn't a valid key |
| `get_client_positions` with a made-up GUID | An error: unknown clientKey |

## 5. Ask again

Reconnect [Copilot](030-connect-copilot.md#after-adding-a-tool) and [Claude Code](040-connect-claude-code.md#after-adding-a-tool), so they see the new tool. Then ask each of them, in a new chat:

```text
What does Giovanny Thompson hold?
```

It should take two calls: `find_clients`, then `get_client_positions`.

## Troubleshooting

- **Copilot still calls `get_accounts` and `get_positions`:** it hasn't seen the new tool. Restart the server, reconnect Copilot, and start a new chat.
- **The tool says "The server couldn't complete this request":** the real error is in the server's terminal. The usual cause is that `db-init` didn't run, or stopped with an error, so the procedure or its grant is missing.
- **`db-init` fails:** a mistake in the SQL. Its output names the line.

## If you get stuck

Your code will look a bit different from the video: the AI writes it fresh each time. The finished tool, which passes every test, is on the [`v2-example-1`](https://github.com/Code-Express-AI/trading-mcp-dotnet/tree/v2-example-1) branch. Compare with it, or switch to it and carry on from there. `git stash -u` puts your own changes aside first, new files included:

```sh
git fetch
git stash -u
git switch v2-example-1
git pull
```

Then [load it](#3-load-it).
