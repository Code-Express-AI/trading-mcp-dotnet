# Quick start troubleshooting

Fixes for the [quick start](../README.md#quick-start), by step:

1. [Docker and SQL Server](#docker-and-sql-server): steps 1 and 2
2. [Loading the data](#loading-the-data): step 2
3. [The MCP server](#the-mcp-server): step 3
4. [Embeddings](#embeddings): step 6
5. [Copilot and Claude Code](#copilot-and-claude-code): steps 4 and 7

Run every command from the repository root. Most tools here explain their own problems, so read the last lines of their output first.

## Docker and SQL Server

- **A command fails in Command Prompt or Git Bash on Windows**, for example `'cp' is not recognized`: use PowerShell, the default terminal in Windows Terminal and VS Code.
- **`no configuration file provided: not found`:** you're not in the repository folder. Run `cd trading-mcp-dotnet`, then try again.
- **Docker Desktop isn't running:** Docker commands fail with `open //./pipe/dockerDesktopLinuxEngine: The system cannot find the file specified` on Windows, or `Cannot connect to the Docker daemon` on macOS and Linux. Start Docker Desktop (`docker desktop start`, or from the Start menu or Applications folder), then try again.
- **Port 1433 is already in use** (common on Windows): SQL Server or SQL Server Express is installed on your machine. Stop that SQL Server service, then run `docker compose up -d --wait` again.
- **The container is unhealthy:** usually a `SA_PASSWORD` that's too weak, if you changed it. Check with `docker compose logs sqlserver`.
- **Apple Silicon Macs:** SQL Server only ships x64 images. Docker Desktop runs it under Rosetta automatically: a little slower, but nothing to change.

## Loading the data

- **"The database already contains data":** the data is already loaded, so you can carry on. To delete it and load new data, run `dotnet run --project DataGenerator -- --reset`.
- **Login failed after changing `SA_PASSWORD`:** the password only applies when the container is first created. Run `docker compose down -v` to delete the database, then start again from `docker compose up -d --wait`.

## The MCP server

- **"Database check failed":** the warning says why, for example a wrong password or a stopped container. The server still starts, but tool calls fail until it's fixed.
- **A setting is missing:** the server prints one line saying what to set, and exits. With the quick start, check that `.env` exists in the repository root (`cp .env.example .env`).
- **Port 5080 is in use:** run `dotnet run --project McpServer --urls http://localhost:5081`, and use that port when you connect Copilot or Claude Code.
- **[http://localhost:5080/health](http://localhost:5080/health) doesn't answer:** the server isn't running, or it stopped. Look at its terminal.

## Embeddings

- **The download fails:** the model comes from `huggingface.co`, about 90 MB, the first time only. On a work network, a proxy or firewall may block it: try from home. Run the command again to retry: a file that finished downloading isn't downloaded again.
- **"The downloaded … doesn't match the expected file":** the file arrived damaged, or changed. It was deleted, so run the command again.
- **"Some KYC notes can't be searched yet"** when you ask a question: the embeddings aren't loaded. Run `dotnet run --project DataGenerator -- --embeddings-only`.
- **`--reset` with `--embeddings-only` is refused:** `--reset` reloads the data. To reload everything, data and embeddings, run `dotnet run --project DataGenerator -- --reset --all`.

## Copilot and Claude Code

Each has its own troubleshooting: [Connect GitHub Copilot](030-connect-copilot.md#troubleshooting) and [Connect Claude Code](040-connect-claude-code.md#troubleshooting).
