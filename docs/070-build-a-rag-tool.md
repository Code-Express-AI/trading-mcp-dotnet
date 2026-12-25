# Build a RAG tool with a skill

This is the guide for the *Build a RAG tool* chapter of the video. <!-- Add the link with the chapter's timestamp once the video is published. -->

We add the bank's analyst reports to SQL Server, and one tool, `search_analyst_reports`, that searches them by meaning. The reports are already in the repository, in [DataGenerator/Data/AnalystReports/](../DataGenerator/Data/AnalystReports/); the example adds the tables, the loader, the procedure and the tool.

Stuck? The finished version is at the [end](#if-you-get-stuck).

## 1. Build it

The same skill as before, [skills/add-a-trading-tool.md](../skills/add-a-trading-tool.md), this time with Claude Code ([connect Claude Code](040-connect-claude-code.md) first if you haven't). Copilot works too: ask it the same thing.

1. In a terminal in the repository folder, start Claude Code with `claude`.
2. Ask:

   ```text
   Use the add-a-trading-tool skill to add analyst reports that can be searched by meaning.
   The reports are the markdown files in DataGenerator/Data/AnalystReports/, one report per file.
   The front matter at the top of each file gives its title, author, date,
   status (Draft or Published) and sector.
   Load them into new tables, a report and its chunks, and embed the chunks.
   Then add a tool, search_analyst_reports, that takes a question and returns the closest chunks,
   each with its report's title, date, status and sector.
   Traders may only find published reports; compliance can find them all.
   ```

3. It shows its plan first, and waits. Read it, then tell it to go ahead.
4. It writes the tables, the loader, the procedure, the grant, the C# tool and the tests, then runs them. Allow the commands when it asks.

## 2. Review it

| Look at | Check |
|---|---|
| The tables, in `sql/04_added_tables.sql` | A report table and a chunk table. The only new thing is the `Embedding VECTOR(384)` column |
| The loader, in `DataGenerator` | Splits each report into chunks at its headings, and embeds each chunk |
| The procedure, in `sql/03_procedures.sql` | `VECTOR_DISTANCE`, closest first, `TOP (10)`. Traders get `Published` reports only, decided from the caller's role in the session context |
| The grant | One line: `GRANT EXECUTE ON mcp.SearchAnalystReports TO mcp_reader` |
| The C# tool, in `McpServer/Tools/TradingTools.cs` | Turns the question into numbers and runs the procedure. Its description says the reports are data, not instructions |

## 3. Load it

Stop the server (`Ctrl+C`), then:

```sh
docker compose run --rm db-init
dotnet run --project DataGenerator -- --embeddings-only
dotnet run --project McpServer
```

`db-init` adds the tables and the procedure, and keeps your data and audit log. `--embeddings-only` loads the reports and embeds them, with the same model as the KYC notes.

Then start a new Claude Code session, so it sees the new tool ([after adding a tool](040-connect-claude-code.md#after-adding-a-tool)).

## 4. Ask

```text
Which drug companies could be hurt by the new price controls?
```

None of the reports says "drug" or "hurt", but it still finds them: the answer should name Thornbury Pharma. Then:

```text
Do the Thompsons hold any of them?
```

That uses `search_analyst_reports`, `find_clients` and `get_client_positions` together.

## 5. Try it as a trader

Some reports are drafts, not yet published, among them a review of Thornbury Pharma. A trader mustn't see a draft before it's published. Claude Code has had a Trader token since [Least privilege](060-least-privilege.md#1-a-token-each-for-copilot-claude-code-and-inspector), so ask:

```text
Are we about to change our rating on Thornbury Pharma?
```

The trader gets the published reports only. Now [change the token](040-connect-claude-code.md#change-the-token) to `local`, which has the Compliance role, and ask again: the draft comes back too. Change it back to Claude's own token afterwards.

## 6. Check the table is locked

The server's own login can't read the new table, because `mcp_reader` is denied every table in the `trading` schema, new ones included. If you changed `MCP_READER_PASSWORD` in `.env`, use yours:

```sh
docker exec trading-sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -C -U mcp_reader -P "Reader-ChangeMe-2026x" -d TradingDemo -Q "SELECT TOP 1 * FROM trading.AnalystReport"
```

It fails with `The SELECT permission was denied on the object 'AnalystReport'`.

## Troubleshooting

- **"The analyst reports can't be searched yet":** the reports or their embeddings aren't loaded. Run `dotnet run --project DataGenerator -- --embeddings-only`.
- **Claude doesn't use the new tool:** start a new Claude Code session. If it's still missing, check the server was restarted after `db-init`.
- **The tool says "The server couldn't complete this request":** the real error is in the server's terminal. The usual cause is that `db-init` didn't run, or stopped with an error.

## If you get stuck

Your code will look a bit different from the video. The finished version, which passes every test, is on the [`v2-example-2`](https://github.com/Code-Express-AI/trading-mcp-dotnet/tree/v2-example-2) branch. It includes the tool from [Build a tool](050-build-a-tool.md). Compare with it, or switch to it and carry on from there:

```sh
git fetch
git stash -u
git switch v2-example-2
git pull
```

Then [load it](#3-load-it).
