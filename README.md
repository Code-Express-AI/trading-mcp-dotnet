# Secure, read-only MCP server for SQL Server: a real-world example in C# and .NET

[![build](https://github.com/Code-Express-AI/trading-mcp-dotnet/actions/workflows/build.yml/badge.svg)](https://github.com/Code-Express-AI/trading-mcp-dotnet/actions/workflows/build.yml)

## Project purpose

This project uses MCP to connect AI assistants, such as GitHub Copilot or Claude, to an existing SQL Server database. The example I use is a fictional bank's stock trading system. The assistant can query the data but **can't change anything in the database**.

![Asking Copilot about the trading data](demo.gif)

Watch the [intro video on YouTube](https://youtu.be/4QRRuhrqIQU) to see it in action, including Copilot trying to delete data and failing.

## What is MCP?

MCP (Model Context Protocol) is the open standard that lets AI assistants discover and call tools in your own systems. If you've built a web API, you already know most of it. The difference is who calls it: not code you wrote, but an AI assistant that reads each tool's description and decides for itself what to call. In .NET, turning a method into an MCP tool takes just one attribute: `[McpServerTool]`. Making it safe to point at a real database is the hard part, and that's what this project shows.

## What you'll learn

I'll show you how to:

- **Build a real MCP server, not hello world:**
  - Ten read-only tools that work together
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

![A tool call's path from the host through the MCP server to SQL Server, with every security check it passes](security-layers.png)

"Impossible" means through this server: no tool writes, and the database lets the server run only its own stored procedures, none of which can change the trading data. Prompt injection can still mislead the model or leak what it reads.

## Try it for free

Everything except the optional Azure deployment runs on your own machine. You'll need:

- [Git](https://git-scm.com/)
- [.NET 11 SDK](https://dotnet.microsoft.com/download)
- [Docker Desktop](https://www.docker.com/products/docker-desktop/) (on Windows, use the default WSL 2 backend)
- [VS Code](https://code.visualstudio.com/) with [GitHub Copilot](https://github.com/features/copilot) (the free tier is enough)
- [Node.js](https://nodejs.org/) (optional: only needed to test the server with MCP Inspector)
- An [Azure account](https://azure.microsoft.com/free/) (optional: only for the Azure deployment guide)

All of it is free for personal use. SQL Server runs in Docker as the free Developer edition, and the Azure deployment fits within Azure's free tiers for App Service and Azure SQL Database.

Some of you can't run Docker, or host a database at all, on a work machine because of security restrictions. That's fine: everything here works on a personal machine at home.

## Quick start

Apart from generating the token, these commands work unchanged in PowerShell, macOS and Linux. After step 1, run everything from the repository root. For an explanation of each step, see the [step-by-step guides](#step-by-step-guides), which also cover troubleshooting.

**1. Get the code:**

```sh
git clone https://github.com/Code-Express-AI/trading-mcp-dotnet.git
cd trading-mcp-dotnet
```

**2. Create your settings.** Copy the example file:

```sh
cp .env.example .env
```

Open `.env` in VS Code (files starting with a dot are hidden in Finder and Explorer). Change the two passwords, then generate a token and paste it in as `MCP_TOKEN`:

Windows (PowerShell):

```powershell
[guid]::NewGuid().ToString('N') + [guid]::NewGuid().ToString('N')
```

macOS / Linux:

```bash
openssl rand -hex 32
```

**3. Start the database and load the data.** The first command starts Docker Desktop and waits until it's ready:

```sh
docker desktop start
docker compose up -d --wait
docker compose run --rm db-init
dotnet run --project DataGenerator
```

> **Note:** If `docker compose` reports `no configuration file provided: not found`, you're not in the repository folder. Run `cd trading-mcp-dotnet`, then run the commands again.

**4. Run the MCP server.** It reads its settings from `.env`:

```sh
dotnet run --project McpServer
```

**5. Check it's running.** Open [http://localhost:5080/health](http://localhost:5080/health) in a browser. It should return `{"status":"ok"}`.

If a step fails, see the troubleshooting section of [guide 1](docs/01-docker-database.md#troubleshooting) for the database, or [guide 2](docs/02-run-server-and-inspector.md#troubleshooting) for the server.

Next, test the tools with MCP Inspector in [guide 2](docs/02-run-server-and-inspector.md), or jump straight in and ask Copilot or Claude Code questions in [guide 3](docs/03-copilot-or-claude-code.md).

## Videos

| # | Video | Guide |
|---|-------|-------|
| 1 | [Intro demo: Copilot answers questions from the database, but our security layers stop it deleting anything](https://youtu.be/4QRRuhrqIQU) | – |
| 2 | [Set up SQL Server in Docker, and the database security behind it](https://youtu.be/OSnbjGC1-80) | [Guide 1](docs/01-docker-database.md) |
| 3 | [Run the MCP server, test it with MCP Inspector, then connect Copilot and Claude Code](https://youtu.be/C5sKerNQ2ro) | [Guides 2](docs/02-run-server-and-inspector.md) and [3](docs/03-copilot-or-claude-code.md) |
| 4 | [MCP tools in C#: the server's code, named tokens, and why I didn't use SQL MCP Server](https://youtu.be/K-cdgviUePM) | [Architecture](#architecture) |
| 5 | [Securing the server: the request checks in code, what my review caught, and the lethal trifecta](https://youtu.be/YniPEo3axi0) | [Security design](#security-design) |
| 6 | [Deploy the MCP server to Azure securely, on the free tier](https://youtu.be/GnYsFlmECE8) | [Guide 4](docs/04-azure-deployment.md) |
| 7 | [Entra ID security for the MCP server on Azure](https://youtu.be/alQYFXMi1cI) | [Guide 5](docs/05-entra-id.md) |

The code shown in these videos is tagged [`v1-videos-1-7`](https://github.com/Code-Express-AI/trading-mcp-dotnet/tree/v1-videos-1-7). To run v1 yourself, use the [`release/v1`](https://github.com/Code-Express-AI/trading-mcp-dotnet/tree/release/v1) branch: v1 gets fixes for real vulnerabilities only, until 28 Feb 2027.

The guide for [running with a local model](docs/06-local-llm.md) is already here. A video for it may follow, depending on viewer demand.

## Architecture

Many MCP database examples give the model a tool that runs any SQL it writes. I don't: the model can only call ten fixed tools, each backed by a stored procedure, apart from `get_started`, which reads nothing from the database. The model decides which tool to call; the host makes the call and returns the result. The security doesn't rely on the model behaving: even if it's tricked into asking for something it shouldn't, the server and the database refuse. If it makes too many calls in quick succession, a rate limit stops it.

- **Server:** ASP.NET Core minimal API and Dapper
- **Database:** SQL Server, accessed only through stored procedures
- **Authentication:** named bearer tokens locally, Microsoft Entra ID (formerly Azure Active Directory) in production
- **Secrets:** .NET user-secrets and the git-ignored `.env` file, never in source control

## The tools

| Tool | Example question |
|---|---|
| `get_dataset_info` | What data is there, and what's the latest price date? |
| `search_instruments` | Which pharma companies are listed? |
| `get_price_history` | How has Brightwater Pharma's share price moved this year? |
| `get_top_movers` | What were the biggest movers on the last trading day? |
| `find_accounts` | Find the accounts for a client called Thompson. |
| `list_trades` | What did that account trade last month? |
| `get_positions` | What does that account hold, and is it up or down? |
| `get_portfolio_summary` | Summarise that account's portfolio by sector. |
| `search_kyc_notes` (compliance only) | Do any KYC notes raise concerns about Thompson's source of funds? |
| `get_started` | I need help with this MCP server. What can it do? |

You ask in plain English, and the model picks the tools, often several for one question. For example, "Do any of Thompson's accounts hold yesterday's three biggest losers?" uses `find_accounts`, `get_top_movers` and `get_positions`. Our tools only return rows of data as JSON. The model combines them into the answer, as the demo at the top of this page shows.

Tool descriptions help the model; prompts help you. The server also offers three MCP prompts, ready-made recipes that tell the model which tools to call, in which order, and when to stop and ask: `client_review`, `market_overview` and `kyc_review` (compliance only). Type `/` in the chat and pick one, for example `/mcp.trading.client_review` in VS Code or `/mcp__trading__client_review` in Claude Code. Or ask for help, and the model calls `get_started` to list them. They're in [TradingPrompts.cs](McpServer/Prompts/TradingPrompts.cs).

Each tool is a few lines. Here's `find_accounts`, from [TradingTools.cs](McpServer/Tools/TradingTools.cs):

```csharp
[McpServerTool(Name = "find_accounts", ReadOnly = true)]
[Description("Finds client accounts by (part of) the client's name, by the client's country, or both. " +
             "Returns at most 25. Account numbers are masked for privacy, so use the returned accountKey in the other tools.")]
public Task<IReadOnlyList<Account>> FindAccounts(
    [Description("At least 2 characters of the client's name, e.g. 'Thompson'. Optional if country is given.")] string name = "",
    [Description("The client's country, full English name, e.g. 'United Kingdom'. Optional if name is given.")] string country = "",
    CancellationToken ct = default) =>
    audit.RunAsync("find_accounts", new { name, country }, () =>
    {
        ToolArguments.Require(!string.IsNullOrWhiteSpace(name) || !string.IsNullOrWhiteSpace(country),
            "Give name (at least 2 characters, for example 'Thompson'), country (for example 'United Kingdom'), or both.");
        ToolArguments.Require(string.IsNullOrWhiteSpace(name) || name.Trim().Length >= 2, "name must be at least 2 characters, for example 'Thompson'.");
        ToolArguments.Require(name is null || name.Length <= 100, "name must be at most 100 characters.");
        ToolArguments.Require(country is null || country.Length <= 50, "country must be at most 50 characters.");
        return repo.FindAccounts(
            string.IsNullOrWhiteSpace(name) ? null : ToolArguments.RequirePlainText(name, nameof(name)),
            string.IsNullOrWhiteSpace(country) ? null : ToolArguments.RequirePlainText(country.Trim(), nameof(country)),
            ct);
    });
```

- **`[Description]`** is written for the model, not for people. It's how the model knows when to call the tool, and what to do with the result.
- **`ToolArguments.Require`** rejects a bad argument with a message that tells the model how to fix it.
- **`ToolArguments.RequirePlainText`** lets through only letters, digits, spaces and `' - .`. SQL Server's collation ignores some invisible characters, so two of them would otherwise pass the 2-character minimum and match every client.
- **`audit.RunAsync`** records every call, including rejected ones.
- **`repo.FindAccounts`** calls one stored procedure. That's all the database lets the server do.

## Step-by-step guides

The detailed guides walk you through each step, explain why I built it that way, and cover testing, troubleshooting and the optional setups.

1. [Set up the database, and see how it's locked down](docs/01-docker-database.md)
2. [Run the MCP server and test it with MCP Inspector](docs/02-run-server-and-inspector.md)
3. [Connect Copilot or Claude Code, then ask questions](docs/03-copilot-or-claude-code.md)
4. Optional: [Deploy the database and MCP server to Azure](docs/04-azure-deployment.md)
5. Optional: [Sign in with Microsoft Entra ID on Azure](docs/05-entra-id.md)
6. Optional: [Use a local model](docs/06-local-llm.md)

## Tests

Unit tests need nothing installed. Integration tests run against the local Docker SQL Server and prove the security holds: the MCP login can't read or change the tables directly, holds no permission beyond an exact list, and sees only its caller's clients. Every procedure call is recorded, and nobody, not even `sa`, can change or delete an audit row. If SQL Server isn't running, they're skipped with the reason. GitHub Actions runs every test on every push, and there a missing database fails the build instead.

```sh
dotnet test XTests/XTests.csproj                                     # all tests
dotnet test XTests/XTests.csproj --filter 'Category!=Integration'   # unit tests only
dotnet test XTests/XTests.csproj --collect:"XPlat Code Coverage"     # with coverage
```

## Security design

Each layer grants only what's needed, and holds even if the one above it fails.

| Layer | Protection |
|---|---|
| Who can call | Named bearer tokens locally, [Microsoft Entra ID](docs/05-entra-id.md) in production. Only the expected host names are accepted, which blocks DNS-rebinding attacks |
| How often | A rate limit for each caller |
| What they can ask | Ten fixed, read-only tools, with every argument checked |
| What the database allows | `EXECUTE` on the stored procedures and nothing else: `DENY` on every table, fixed columns, row limits, no dynamic SQL |
| Which rows | Row-level security: each caller sees only the clients it's mapped to, and their accounts and trades |
| What leaks | Account numbers and emails are masked, and unexpected database errors never reach the model, only a generic message |
| What's recorded | Every call, in an append-only ledger table whose rows even `sa` can't change or delete. `sa` could still drop the whole database and rebuild it, so on Azure the digests go to immutable Blob Storage, out of `sa`'s reach, and checking the database against them reveals the tampering ([guide 4](docs/04-azure-deployment.md#optional-auditing-and-ledger-digests)). The server writes a row with the outcome, and each stored procedure writes its own before it returns any data, so a call that bypasses the server still leaves a row |

There's nothing for server-side request forgery (SSRF) to exploit: no tool takes a URL, and the server only connects to its own database and, with Entra ID, to Microsoft's sign-in service, both at addresses set in configuration. In short, SSRF does not apply.

Where a reporting copy of the data or a semantic layer already exists, I'd point the server at that rather than at the system the business runs on; many companies don't have one, so this example doesn't assume one. A read-only replica won't work as it stands: each stored procedure writes its own audit rows, and a replica refuses writes.

Before using this pattern with a real database, see [Before you go to production](docs/before-production.md).

## Tested with

| Component | Version | Date checked |
|-----------|---------|--------------|
| .NET SDK | 11.0.x | 22-Dec-2026 |
| ModelContextProtocol.AspNetCore | 2.4.1 | 22-Dec-2026 |
| SQL Server container | 2025-latest | 22-Dec-2026 |
| Host / model | VS Code 1.143.1 / Copilot free tier, Auto model selection (Copilot picked gpt-6-luna) | 12-Nov-2026 |
| Host / model | Claude Code 2.1.309 / Claude Opus 5.5 | 12-Nov-2026 |

The MCP SDK and its authorization support are changing quickly. If something doesn't work, check the [C# SDK's issues](https://github.com/modelcontextprotocol/csharp-sdk/issues) for known problems.

## Where to look in the code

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

## Licence

Copyright © 2026 Liam Grossmann, trading as [Code Express AI](https://codeexpress.ai).

- **Code:** [Apache License 2.0](LICENSE). This covers the C# projects, SQL scripts, Docker files, tests, and code snippets in the documentation.
- **Documentation:** [CC BY-SA 4.0](LICENSE-DOCS). This covers this README and the guides in [docs/](docs/).
- **Videos:** © Liam Grossmann. All rights reserved.

You can use the code at work, including in commercial software. Keep the [NOTICE](NOTICE) file in any copy you distribute.

If you publish an adapted version of the documentation, such as a blog post, a book or a course, credit Liam Grossmann and Code Express AI, link to this repository, and release your version under CC BY-SA 4.0.

Neither licence lets you use the Code Express AI name to promote your own work.

---

Made by Liam from [Code Express AI](https://codeexpress.ai). Check out my tutorials on [YouTube](https://www.youtube.com/@CodeExpressAI).

Connecting AI to your own systems? [Book a free 30-minute call](https://codeexpress.ai/#contact) and we'll talk it through.
