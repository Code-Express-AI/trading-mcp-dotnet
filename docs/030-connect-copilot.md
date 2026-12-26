# Connect GitHub Copilot

This is the guide for the *Connect Copilot* chapter of the video. <!-- Add the link with the chapter's timestamp once the video is published. -->

It connects GitHub Copilot in VS Code to the MCP server, so you can ask questions about the trading data in plain English. The [quick start](../README.md#quick-start) points here at step 4, and so do the later chapters whenever a new tool needs Copilot to reconnect.

## 1. Add the server to VS Code

**If the server is running, stop it first** (`Ctrl+C` in its terminal). Add the configuration first, then start the server: that's the order that works reliably.

Open the Command Palette (`Ctrl+Shift+P` on Windows and Linux, `Cmd+Shift+P` on macOS) and run **MCP: Open User Configuration**. Choose **Copilot Global (Recommended) mcp-config.json**, not **VS Code User Configuration (Legacy) mcp.json**. VS Code opens `.copilot/mcp-config.json` in your home folder.

![Open User MCP Configuration: Copilot Global, Recommended, mcp-config.json](images/azure/vscode-00-open-user-config.png)

Add the `trading` server below. If the file already lists other servers, add `trading` alongside them inside `mcpServers`.

```json
{
  "mcpServers": {
    "trading": {
      "type": "http",
      "url": "http://localhost:5080/mcp",
      "headers": {
        "Authorization": "Bearer Token-ChangeMe-2026x-at-least-32-characters"
      }
    }
  }
}
```

That's the `MCP_TOKEN` value from `.env.example`. If you changed `MCP_TOKEN` in `.env`, or set your own tokens in user-secrets, use that token instead.

The token is stored as plain text, but only in your user configuration, not in the repository. Never put it in a `.vscode/mcp.json` file inside a repository, where it could be committed.

Save the file. Older versions of VS Code don't offer the choice and open `mcp.json` straight away. That file uses `"servers"` instead of `"mcpServers"`; the rest of the block is the same.

## 2. Start the server

From the repository root, and leave it running:

```sh
dotnet run --project McpServer
```

## 3. Check it's connected

Open Copilot Chat and switch it to **Agent** mode. If VS Code asks whether you trust the `trading` server, confirm. Then ask:

```text
List the tools on the trading MCP server, then call one to check it works.
Use the server, not the code in this repository.
```

Copilot can read the repository, so if you just ask what tools there are, it may answer from the source code instead. Check that it shows a tool call.

Now ask a real question, one that needs several tools:

```text
Do any of Giovanny Thompson's accounts hold last week's three biggest losers? If so how much were the losses?
```

Copilot may ask you to approve each tool call before it runs. That's VS Code's own safeguard, and a good one to leave on.

## After adding a tool

Copilot reads the list of tools when it connects. After you add a tool and restart the server, run **MCP: List Servers** from the Command Palette, select `trading`, and choose **Restart**. The new tool then shows in the tools picker.

## Troubleshooting

- **No trading tools in the tools picker:** check the server is running and [http://localhost:5080/health](http://localhost:5080/health) returns `{"status":"ok"}`, then restart `trading` as in [After adding a tool](#after-adding-a-tool).
- **401 or "unauthorized" errors:** the token doesn't match. Check that the header reads `Bearer ` followed by the exact token, with no `<` or `>` left in, then restart `trading`.
- **"Input and command variables are not supported by the Copilot harness":** the configuration uses `${input:...}`. Replace it with the token itself, as in step 1, and delete the `inputs` block.
- **"Failed to read configuration from .../.copilot/mcp-config.json: mcpServers: Required":** the file is empty, or has `"servers"` instead of `"mcpServers"`. Fix it as in step 1, then restart VS Code.
- **Copilot lists the tools but never calls them:** it's reading them from the code. Ask again as in step 3, telling it to use the server.
- **A client can't be found, or there are fewer accounts than expected:** you're using a token from user-secrets that sees only some clients. The `MCP_TOKEN` token from `.env` sees them all.

## Other MCP hosts

Any MCP host that can connect to a remote (HTTP) server and send an `Authorization` header can use the server, with the same URL and token. See your host's documentation for how to add a server.
