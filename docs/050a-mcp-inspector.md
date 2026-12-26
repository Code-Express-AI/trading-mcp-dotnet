# Test the server with MCP Inspector

This is the guide for MCP Inspector, which the video uses in the *Build a tool* chapter. <!-- Add the link with the chapter's timestamp once the video is published. -->

[MCP Inspector](https://github.com/modelcontextprotocol/inspector) is the MCP project's own testing tool. It's an MCP client, like Copilot, but with no AI model in it: you choose the tool and its arguments, and you see exactly what comes back. If something works in Inspector but not in Copilot, the problem is in the host's configuration, not the server.

Inspector needs [Node.js](https://nodejs.org/), the only part of the project that does. It's optional: if you can't run `npx` on a work machine, skip it. [Postman](https://www.postman.com/) can also connect to MCP servers, with the same URL and header as below.

## 1. Start Inspector

Start the MCP server first, if it isn't running (`dotnet run --project McpServer`).

On Windows, run this once first, otherwise Windows PowerShell refuses to run `npx` and says `running scripts is disabled on this system`. It only changes the setting for your user account. Answer `Y` if it asks:

```powershell
Set-ExecutionPolicy -ExecutionPolicy RemoteSigned -Scope CurrentUser
```

Then, in a second terminal:

```sh
npx @modelcontextprotocol/inspector
```

The first run asks "Ok to proceed? (y)": press Enter. Inspector opens in your browser. If it doesn't, copy the address it prints, including the token in it.

## 2. Connect

1. Set the transport type to **Streamable HTTP**.
2. Set the URL to `http://localhost:5080/mcp`.
3. Add a header named `Authorization` with the value `Bearer Token-ChangeMe-2026x-at-least-32-characters`. That's the `MCP_TOKEN` value from `.env.example`: if you changed it, or set your own tokens in user-secrets, use that token instead. Include the word `Bearer` and the space.
4. Set **Protocol Era** to **modern**: the server only speaks MCP protocol 2026-07-28.
5. Select **Connect**.

Inspector's screens change between versions, so the labels may differ, but the settings stay the same.

## 3. Look at the tools

Open the tools list and select a tool to see its description and arguments. The description is exactly what a model reads when it decides which tool to call.

After you add a tool and restart the server, select **Disconnect**, then **Connect**, and list the tools again.

## 4. Call a tool, and try the guards

Run `find_clients` with `name` set to `Thompson`. The result comes back as JSON, as a model would receive it. Then give it bad arguments:

| Call | What comes back |
|---|---|
| `find_clients` with `name` = `a` | An error: name must be at least 2 characters |
| `find_clients` with `name` = `%%` | An error: name may only contain letters, digits, spaces, apostrophes, hyphens and full stops |
| `get_top_movers` with `count` = `50` | An error: count must be between 1 and 20 |
| `get_price_history` with `ticker` = `NOPE` | An error: unknown ticker, use `search_instruments` |

Each error is marked as an error and says what to do instead, so a model can correct itself.

## The command line

Inspector also has a command-line mode, for quick checks. From the repository root, load the token from `.env`:

Windows (PowerShell):

```powershell
$token = ((Get-Content .env) -match '^MCP_TOKEN=') -replace '^MCP_TOKEN=', ''
```

macOS / Linux:

```sh
token=$(grep '^MCP_TOKEN=' .env | cut -d= -f2-)
```

Then:

```sh
npx @modelcontextprotocol/inspector --cli http://localhost:5080/mcp --protocol-era modern --header "Authorization: Bearer $token" --method tools/list
npx @modelcontextprotocol/inspector --cli http://localhost:5080/mcp --protocol-era modern --header "Authorization: Bearer $token" --method tools/call --tool-name find_clients --tool-arg name=a
```

On Windows, each command may first print a few `[mcp-inspector]` lines about the OS keychain: they're harmless. The second command shows a rejected call: `"isError": true`, and the message the model would get.

## Troubleshooting

- **`npx` isn't recognised after installing Node.js:** open a new terminal. In VS Code on Windows, quit VS Code and reopen it from the Start menu.
- **`npx` won't run, or can't download Inspector** (common on work machines): skip Inspector. Copilot and Claude Code test the same tools.
- **"This server needs MCP protocol 2026-07-28":** set **Protocol Era** to **modern**, or add `--protocol-era modern` on the command line.
- **Inspector can't connect, or says authentication is required:** check the URL ends in `/mcp`, and that the header value is `Bearer ` followed by the exact token.
