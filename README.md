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

![A tool call's path from the host through the MCP server to SQL Server, with every security check it passes](security-layers.png)

"Impossible" means through this server: no tool writes, and the database lets the server run only its own stored procedures, none of which can change the trading data. Prompt injection can still mislead the model or leak what it reads.

## Try it for free

Everything except the optional Azure deployment runs on your own machine. You'll need:

- [Git](https://git-scm.com/)
- [.NET 11 SDK](https://dotnet.microsoft.com/download)
- [Docker Desktop](https://www.docker.com/products/docker-desktop/) (on Windows, use the default WSL 2 backend)
- [VS Code](https://code.visualstudio.com/) with [GitHub Copilot](https://github.com/features/copilot) (the free tier is enough)
- [Claude Code](docs/040-connect-claude-code.md) (optional: needs a paid Claude plan, Pro or above)
- [Node.js](https://nodejs.org/) (optional: only needed to test the server with [MCP Inspector](docs/050a-mcp-inspector.md))
- An [Azure account](https://azure.microsoft.com/free/) (optional: only for the Azure deployment guide)

All of it is free for personal use. SQL Server runs in Docker as the free Developer edition, and the Azure deployment fits within Azure's free tiers for App Service and Azure SQL Database.

Some of you can't run Docker, or host a database at all, on a work machine because of security restrictions. That's fine: everything here works on a personal machine at home.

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
How did Giovanny Thompson's accounts do last week?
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

Type `/` in the chat and pick one: `/mcp.trading.client_review` in VS Code, `/mcp__trading__client_review` in Claude Code. They're in [TradingPrompts.cs](McpServer/Prompts/TradingPrompts.cs) and [GetStartedTool.cs](McpServer/Tools/GetStartedTool.cs).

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
