# v2 scratchpad

Anything we're not sure belongs in the v2 README goes here until we decide. Not linked from anywhere.

## To do

- **Redraw `security-layers.png` for v2.** The README says "everything you see in the diagram below, including deploying it to Azure with Entra ID", but the diagram is v1: titled Local, eight tools with `find_accounts`, no RAG. It needs Azure and Entra ID, Grafana (threat detection), the v2 tools (`find_clients`, `get_accounts`, the search tools) and the AnalystReport and KycNote tables.

## "What you'll learn" list, moved from the README (23 Dec 2026)

Replaced by one sentence pointing at the diagram.

I'll show you how to:

- **Build a real MCP server, not hello world:**
  - Read-only MCP tools that work together, built with a skill in Copilot or Claude Code
  - RAG: search by meaning in SQL Server 2025, behind the same security
  - Descriptions that help the model pick the right tool
  - Errors the model can act on
  - Logging of rejected requests, so token guessing and flooding leave a trace
  - Tests
- **Lock it down in layers, so each security layer holds even if the one above fails:**
  - Token authentication
  - Rate limits
  - Fixed, read-only tools with argument checks
  - Stored-procedure-only database access
  - Row-level security, so each caller sees only its own clients
  - Data masking
  - A database audit log of every tool call, written by both the server and the database itself, whose rows even `sa` can't change or delete, and where a saved digest reveals any other tampering

## Moved from the README (23 Dec 2026)

Moved unchanged, as they were on `v2` at f5df583. Links are relative to the repository root, so they don't work from this folder.

### Videos

| # | Video | Guide |
|---|-------|-------|
| 1 | [Intro demo: Copilot answers questions from the database, but our security layers stop it deleting anything](https://youtu.be/4QRRuhrqIQU) | – |
| 2 | [Set up SQL Server in Docker, and the database security behind it](https://youtu.be/OSnbjGC1-80) | [Guide 1](docs/901-docker-database.md) |
| 3 | [Run the MCP server, test it with MCP Inspector, then connect Copilot and Claude Code](https://youtu.be/C5sKerNQ2ro) | [Guides 2](docs/902-run-server-and-inspector.md) and [3](docs/03-copilot-or-claude-code.md) |
| 4 | [MCP tools in C#: the server's code, named tokens, and why I didn't use SQL MCP Server](https://youtu.be/K-cdgviUePM) | [Architecture](#architecture) |
| 5 | [Securing the server: the request checks in code, what my review caught, and the lethal trifecta](https://youtu.be/YniPEo3axi0) | [Security design](#security-design) |
| 6 | [Deploy the MCP server to Azure securely, on the free tier](https://youtu.be/GnYsFlmECE8) | [Guide 4](docs/100-azure-deployment.md) |
| 7 | [Entra ID security for the MCP server on Azure](https://youtu.be/alQYFXMi1cI) | [Guide 5](docs/110-entra-id.md) |

The code shown in these videos is tagged [`v1-videos-1-7`](https://github.com/Code-Express-AI/trading-mcp-dotnet/tree/v1-videos-1-7). To run v1 yourself, use the [`release/v1`](https://github.com/Code-Express-AI/trading-mcp-dotnet/tree/release/v1) branch: v1 gets fixes for real vulnerabilities only, until 28 Feb 2027.

The guide for [running with a local model](docs/900-local-llm.md) is already here. A video for it may follow, depending on viewer demand.

### Architecture

Many MCP database examples give the model a tool that runs any SQL it writes. I don't: the model can only call ten fixed tools, each backed by a stored procedure, apart from `get_started`, which reads nothing from the database. The model decides which tool to call; the host makes the call and returns the result. The security doesn't rely on the model behaving: even if it's tricked into asking for something it shouldn't, the server and the database refuse. If it makes too many calls in quick succession, a rate limit stops it.

- **Server:** ASP.NET Core minimal API and Dapper
- **Database:** SQL Server, accessed only through stored procedures
- **Authentication:** named bearer tokens locally, Microsoft Entra ID (formerly Azure Active Directory) in production
- **Secrets:** .NET user-secrets and the git-ignored `.env` file, never in source control

### The tools

| Tool | Example question |
|---|---|
| `get_dataset_info` | What data is there, and what's the latest price date? |
| `search_instruments` | Which pharma companies are listed? |
| `get_price_history` | How has Brightwater Pharma's share price moved this year? |
| `get_top_movers` | What were the biggest movers on the last trading day? |
| `find_clients` | Find the clients called Thompson. |
| `get_accounts` | What accounts does Giovanny Thompson have? |
| `list_trades` | What did that account trade last month? |
| `get_positions` | What does that account hold, and is it up or down? |
| `get_portfolio_summary` | Summarise that account's portfolio by sector. |
| `search_kyc_notes` (compliance only) | Do any KYC notes raise concerns about Thompson's source of funds? |
| `get_started` | I need help with this MCP server. What can it do? |

You ask in plain English, and the model picks the tools, often several for one question. For example, "Do any of Giovanny Thompson's accounts hold yesterday's three biggest losers?" uses `find_clients`, `get_accounts`, `get_top_movers` and `get_positions`. Our tools only return rows of data as JSON. The model combines them into the answer, as the demo at the top of this page shows.

Tool descriptions help the model; prompts help you. The server also offers three MCP prompts, ready-made recipes that tell the model which tools to call, in which order, and when to stop and ask: `client_review`, `market_overview` and `kyc_review` (compliance only). Type `/` in the chat and pick one, for example `/mcp.trading.client_review` in VS Code or `/mcp__trading__client_review` in Claude Code. Or ask for help, and the model calls `get_started` to list them. They're in [TradingPrompts.cs](McpServer/Prompts/TradingPrompts.cs).

Each tool is a few lines. Here's `find_clients`, from [TradingTools.cs](McpServer/Tools/TradingTools.cs):

```csharp
[McpServerTool(Name = "find_clients", ReadOnly = true)]
[Description("Finds clients by (part of) their name, by their country, or both. Returns at most 25, each with a clientKey " +
             "for get_accounts. Two clients can share a name: if more than one matches, ask the user which one they mean.")]
public Task<IReadOnlyList<Client>> FindClients(
    [Description("At least 2 characters of the client's name, e.g. 'Thompson'. Optional if country is given.")] string name = "",
    [Description("The client's country, full English name, e.g. 'United Kingdom'. Optional if name is given.")] string country = "",
    CancellationToken ct = default) =>
    audit.RunAsync("find_clients", new { name, country }, () =>
    {
        ToolArguments.Require(!string.IsNullOrWhiteSpace(name) || !string.IsNullOrWhiteSpace(country),
            "Give name (at least 2 characters, for example 'Thompson'), country (for example 'United Kingdom'), or both.");
        ToolArguments.Require(string.IsNullOrWhiteSpace(name) || name.Trim().Length >= 2, "name must be at least 2 characters, for example 'Thompson'.");
        ToolArguments.Require(name is null || name.Length <= 100, "name must be at most 100 characters.");
        ToolArguments.Require(country is null || country.Length <= 50, "country must be at most 50 characters.");
        return repo.FindClients(
            string.IsNullOrWhiteSpace(name) ? null : ToolArguments.RequirePlainText(name, nameof(name)),
            string.IsNullOrWhiteSpace(country) ? null : ToolArguments.RequirePlainText(country.Trim(), nameof(country)),
            ct);
    });
```

- **`[Description]`** is written for the model, not for people. It's how the model knows when to call the tool, and what to do with the result.
- **`ToolArguments.Require`** rejects a bad argument with a message that tells the model how to fix it.
- **`ToolArguments.RequirePlainText`** lets through only letters, digits, spaces and `' - .`. SQL Server's collation ignores some invisible characters, so two of them would otherwise pass the 2-character minimum and match every client.
- **`audit.RunAsync`** records every call, including rejected ones.
- **`repo.FindClients`** calls one stored procedure. That's all the database lets the server do.

### Step-by-step guides

The detailed guides walk you through each step, explain why I built it that way, and cover testing, troubleshooting and the optional setups.

1. [Set up the database, and see how it's locked down](docs/901-docker-database.md)
2. [Run the MCP server and test it with MCP Inspector](docs/902-run-server-and-inspector.md)
3. [Connect Copilot or Claude Code, then ask questions](docs/03-copilot-or-claude-code.md)
4. Optional: [Deploy the database and MCP server to Azure](docs/100-azure-deployment.md)
5. Optional: [Sign in with Microsoft Entra ID on Azure](docs/110-entra-id.md)
6. Optional: [Use a local model](docs/900-local-llm.md)

### Tests

Unit tests need nothing installed. Integration tests run against the local Docker SQL Server and prove the security holds: the MCP login can't read or change the tables directly, holds no permission beyond an exact list, and sees only its caller's clients. Every procedure call is recorded, and nobody, not even `sa`, can change or delete an audit row. If SQL Server isn't running, they're skipped with the reason. GitHub Actions runs every test on every push, and there a missing database fails the build instead.

```sh
dotnet test XTests/XTests.csproj                                     # all tests
dotnet test XTests/XTests.csproj --filter 'Category!=Integration'   # unit tests only
dotnet test XTests/XTests.csproj --collect:"XPlat Code Coverage"     # with coverage
```

### Where to look in the code

- [TradingTools.cs](McpServer/Tools/TradingTools.cs): the tools that read data, their descriptions and argument checks
- [03_procedures.sql](sql/03_procedures.sql): the stored procedures, the security boundary
- [02_security.sql](sql/02_security.sql): the read-only database user, with `DENY` on every table, and row-level security
- [ToolArguments.cs](McpServer/Tools/ToolArguments.cs): the argument checks, including the character allowlist
- [TradingRepository.cs](McpServer/Repository/TradingRepository.cs): one stored-procedure call per method, and the caller passed to the database on every connection
- [AuditService.cs](McpServer/Audit/AuditService.cs): auditing, and errors written for the model
- [McpServerApplication.cs](McpServer/McpServerApplication.cs): the whole server, set up on one page
- [When_The_Mcp_Reader_Bypasses_The_Procedures.cs](XTests/Integration/When_The_Mcp_Reader_Bypasses_The_Procedures.cs) and [When_The_Audit_Log_Is_Tampered_With.cs](XTests/Integration/When_The_Audit_Log_Is_Tampered_With.cs): the tests that prove the database refuses
- [When_Reader_Permissions_Are_Listed.cs](XTests/Integration/When_Reader_Permissions_Are_Listed.cs): fails on any permission the scripts don't grant
- [When_Rows_Are_Filtered_By_Caller.cs](XTests/Integration/When_Rows_Are_Filtered_By_Caller.cs): the tests that prove each caller sees only its own clients
- [When_Procedures_Record_Their_Own_Calls.cs](XTests/Integration/When_Procedures_Record_Their_Own_Calls.cs): the tests that prove every procedure call is recorded, even one that bypasses the server

### Security design

Each layer grants only what's needed, and holds even if the one above it fails.

| Layer | Protection |
|---|---|
| Who can call | Named bearer tokens locally, [Microsoft Entra ID](docs/110-entra-id.md) in production. Only the expected host names are accepted, which blocks DNS-rebinding attacks |
| How often | A rate limit for each caller |
| What they can ask | Ten fixed, read-only tools, with every argument checked |
| What the database allows | `EXECUTE` on the stored procedures and nothing else: `DENY` on every table, fixed columns, row limits, no dynamic SQL |
| Which rows | Row-level security: each caller sees only the clients it's mapped to, and their accounts and trades |
| What leaks | Account numbers and emails are masked, and unexpected database errors never reach the model, only a generic message |
| What's recorded | Every call, in an append-only ledger table whose rows even `sa` can't change or delete. `sa` could still drop the whole database and rebuild it, so on Azure the digests go to immutable Blob Storage, out of `sa`'s reach, and checking the database against them reveals the tampering ([guide 4](docs/100-azure-deployment.md#optional-auditing-and-ledger-digests)). The server writes a row with the outcome, and each stored procedure writes its own before it returns any data, so a call that bypasses the server still leaves a row |

There's nothing for server-side request forgery (SSRF) to exploit: no tool takes a URL, and the server only connects to its own database and, with Entra ID, to Microsoft's sign-in service, both at addresses set in configuration. In short, SSRF does not apply.

Where a reporting copy of the data or a semantic layer already exists, I'd point the server at that rather than at the system the business runs on; many companies don't have one, so this example doesn't assume one. A read-only replica won't work as it stands: each stored procedure writes its own audit rows, and a replica refuses writes.

Before using this pattern with a real database, see [Before you go to production](docs/before-production.md).
