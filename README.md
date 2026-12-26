# Secure, read-only MCP server with RAG for SQL Server: a real-world example in C# and .NET

[![build](https://github.com/Code-Express-AI/trading-mcp-dotnet/actions/workflows/build.yml/badge.svg)](https://github.com/Code-Express-AI/trading-mcp-dotnet/actions/workflows/build.yml)

## Project purpose

This project uses MCP to connect AI assistants, such as GitHub Copilot or Claude, to an existing SQL Server database. The example I use is a fictional bank's stock trading system, with analyst reports to search by meaning (RAG).

![Asking Copilot about the trading data](demo.gif)

Watch the [video on YouTube](TODO) to see it in action, including live demonstrations of prompt injection attacks, threat detection, and layered defenses.

Built for cybersecurity from the ground up, this repo follows the five principles of security:

- Secure by design
- Least privilege
- Keep it simple (KISS)
- Defense in depth
- Separation of duties

## What is MCP?

MCP (Model Context Protocol) is the open standard that lets AI assistants discover and call tools in your own systems. If you've built a web API, you already know most of it. The difference is who calls it: not code you wrote, but an AI assistant that reads each tool's description and decides for itself what to call. In .NET, turning a method into an MCP tool takes just one attribute: `[McpServerTool]`. Making it safe to point at a real database is the hard part, and that's what this project shows.

## What you'll learn

I'll show you how to build everything you see in the diagram below, including deploying it to Azure with Entra ID.[^ef-core]

![A tool call's path from the host through the MCP server to SQL Server, with every security check it passes](security-layers.png)

## Try it for free

You can run everything for free on your local machine. You'll need:

- [Git](https://git-scm.com/)
- [.NET 11 SDK](https://dotnet.microsoft.com/download)
- [Docker Desktop](https://www.docker.com/products/docker-desktop/) (on Windows, use the default WSL 2 backend)
- [VS Code](https://code.visualstudio.com/) with [GitHub Copilot](https://github.com/features/copilot) (the free tier is enough)
- [Claude Code](docs/040-connect-claude-code.md) (optional: needs a paid Claude plan, Pro or above)
- [Node.js](https://nodejs.org/) (optional: only needed to test the server with [MCP Inspector](docs/050a-mcp-inspector.md))
- An [Azure account](https://azure.microsoft.com/free/) (optional: only for the Azure deployment guide)

The Azure deployment, including Entra ID, fits within Azure's free tiers for App Service and Azure SQL Database.

## Quick start

Run these from a terminal, with Docker Desktop running. They work unchanged in PowerShell, macOS and Linux.

### Part 1: ask Copilot

**1. Get the code and start the database.** The settings in `.env.example` work as they are, on your own machine:

```sh
git clone https://github.com/Code-Express-AI/trading-mcp-dotnet.git
cd trading-mcp-dotnet
cp .env.example .env
docker compose pull
docker compose up -d --wait
```

The first time, `docker compose pull` downloads SQL Server, over 2 GB, so it takes a while.

**2. Load the data.** A fictional bank, with its clients, accounts, trades and share prices. None of it is real:

```sh
dotnet run --project DataGenerator
```

It ends with `Done. … open positions across … accounts.`

**3. Start the MCP server,** and leave it running:

```sh
dotnet run --project McpServer
```

Check it's up: [http://localhost:5080/health](http://localhost:5080/health) should say `{"status":"ok"}`.

**4. Connect Copilot:** see [Connect GitHub Copilot](docs/030-connect-copilot.md). Prefer Claude? See [Connect Claude Code](docs/040-connect-claude-code.md) instead.

**5. Ask,** in Copilot Chat's Agent mode, or in Claude Code:

```text
Find the accounts for Giovanny Thompson.
```

```text
Do any of Giovanny Thompson's accounts hold last week's three biggest losers? If so how much were the losses?
```

### Part 2: search by meaning, with Claude

**6. Load the embeddings,** in a second terminal, from the repository root, while the server keeps running. The first time, it downloads a small model (about 90 MB) that runs on your own machine:

```sh
dotnet run --project DataGenerator -- --embeddings-only
```

**7. Connect Claude Code:** see [Connect Claude Code](docs/040-connect-claude-code.md). No Claude plan? Ask Copilot instead.

**8. Ask:**

```text
Do any clients have a suspicious source of funds?
```

If a step fails, see [Quick start troubleshooting](docs/quickstart-troubleshooting.md).

## Help for users: prompts

Tool descriptions help the model; prompts help the people using it. To find out what the server can do, ask:

```text
I'm new here.
Is there any help for me to use the MCP service?
What typical prompts should I use?
```

Many MCP servers neglect to add prompts, and it's a really great way to help users out. The model calls the `get_started` tool, which lists the prompts and some questions to try. The server offers three MCP prompts, ready-made recipes that tell the model which tools to call, in which order, and when to stop and ask:

| Prompt | What it does |
|---|---|
| `client_review` | A client's holdings, profit and loss by sector, biggest positions and recent trades |
| `market_overview` | The latest trading day's biggest movers, and whether each move continues a trend |
| `kyc_review` (compliance only) | A client's KYC file: identity checks, source of funds and follow-ups |

Type `/` in the chat and pick one: `/mcp.trading.client_review` in VS Code, `/mcp__trading__client_review` in Claude Code. Try `client_review` with the name `Thompson`: there's more than one, so it should stop and ask which you mean. The prompts are in [TradingPrompts.cs](McpServer/Prompts/TradingPrompts.cs) and [GetStartedTool.cs](McpServer/Tools/GetStartedTool.cs).

## Tested with

| Component | Version | Date checked |
|-----------|---------|--------------|
| .NET SDK | 11.0.x | 22-Dec-2026 |
| ModelContextProtocol.AspNetCore | 2.4.1 | 22-Dec-2026 |
| SQL Server container | 2025-latest | 22-Dec-2026 |
| Host / model | VS Code 1.143.1 / Copilot free tier, Auto model selection (Copilot picked gpt-6-luna) | 12-Nov-2026 |
| Host / model | Claude Code 2.1.309 / Claude Opus 5.5 | 12-Nov-2026 |

The MCP SDK and its authorization support are changing quickly. If something doesn't work, check the [C# SDK's issues](https://github.com/modelcontextprotocol/csharp-sdk/issues) for known problems.

## Licence

Copyright © 2026–2027 Liam Grossmann, trading as [Code Express AI](https://codeexpress.ai).

- **Code:** [Apache License 2.0](LICENSE). This covers the C# projects, SQL scripts, Docker files, tests, and code snippets in the documentation.
- **Documentation:** [CC BY-SA 4.0](LICENSE-DOCS). This covers this README and the guides in [docs/](docs/).
- **Videos:** © Liam Grossmann. All rights reserved.

You can use the code at work, including in commercial software. Keep the [NOTICE](NOTICE) file in any copy you distribute.

If you publish an adapted version of the documentation, such as a blog post, a book or a course, credit Liam Grossmann and Code Express AI, link to this repository, and release your version under CC BY-SA 4.0.

Neither licence lets you use the Code Express AI name to promote your own work.

---

Made by Liam from [Code Express AI](https://codeexpress.ai). Check out my tutorials on [YouTube](https://www.youtube.com/@CodeExpressAI).

Connecting AI to your own systems? [Book a free 30-minute call](https://codeexpress.ai/#contact) and we'll talk it through.

[^ef-core]: **Prefer EF Core?** I use Dapper because every query is a stored procedure, so EF Core would have little to do. To switch, write your own [ITradingRepository](McpServer/Repository/ITradingRepository.cs) that calls the same procedures with `SqlQuery<T>`. Keep the session context that [TradingRepository](McpServer/Repository/TradingRepository.cs) sets on every connection: row-level security and the audit log depend on it.
