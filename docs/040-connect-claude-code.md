# Connect Claude Code

This is the guide for the *Connect Claude* chapter of the video. <!-- Add the link with the chapter's timestamp once the video is published. -->

It connects Claude Code to the same MCP server Copilot uses. [Claude Code](https://code.claude.com/docs) needs a paid Claude plan (Pro or above) or an Anthropic API key, so unlike the rest of the project it isn't free. Everything Claude does in the video, Copilot can do too.

## 1. Install Claude Code

Skip this if `claude --version` already works.

Windows (PowerShell):

```powershell
irm https://claude.ai/install.ps1 | iex
```

macOS / Linux:

```sh
curl -fsSL https://claude.ai/install.sh | bash
```

The installer shows nothing while it downloads, which can take a minute or two. Then open a new terminal and check it with `claude --version`. The Claude Code extension for VS Code doesn't add the `claude` command, so install it even if you already use the extension.

## 2. Add the server

**Stop the server first** (`Ctrl+C` in its terminal). Otherwise Claude Code can keep using an old token. Then, from the repository root:

```sh
claude mcp add --transport http trading http://localhost:5080/mcp --header "Authorization: Bearer Token-ChangeMe-2026x-at-least-32-characters"
```

That's the `MCP_TOKEN` value from `.env.example`. If you changed `MCP_TOKEN` in `.env`, or set your own tokens in user-secrets, use that token instead.

This adds the server for the folder you run it in only, so run it from the repository root. The output ends with `[project: <path to the repository>]`. Claude Code stores the token in `.claude.json` in your home folder, not in the repository. Don't add `--scope project`: that writes the token to `.mcp.json` in the repository, where it could be committed.

## 3. Start the server and check it's connected

```sh
dotnet run --project McpServer
```

In another terminal, from the repository root, start Claude Code with `claude`, run `/mcp`, and check that `trading` shows as connected. A session that was already running won't see the new server, so start a new one.

Depending on its permission mode, Claude Code either asks you to approve each tool call or runs it straight away. `Shift+Tab` switches between modes.

## After adding a tool

Claude Code reads the list of tools when the session starts. After you add a tool and restart the server, start a new Claude Code session.

## Change the token

To use a different token, stop the server, then from the repository root:

```sh
claude mcp remove trading
claude mcp add --transport http trading http://localhost:5080/mcp --header "Authorization: Bearer <token>"
```

Start the server again, then a new Claude Code session. `claude mcp list` shows which servers Claude Code has for this folder, and whether each one connects.

## Troubleshooting

- **A new terminal still says `claude` isn't found:** the install folder isn't on your PATH. Add it, then open another new terminal.

  Windows (PowerShell):

  ```powershell
  [Environment]::SetEnvironmentVariable("Path", [Environment]::GetEnvironmentVariable("Path", "User") + ";$env:USERPROFILE\.local\bin", "User")
  ```

  macOS / Linux (on Linux with bash, use `~/.bashrc` instead of `~/.zshrc`):

  ```sh
  echo 'export PATH="$HOME/.local/bin:$PATH"' >> ~/.zshrc
  ```

  In VS Code on Windows, a new terminal isn't enough: quit VS Code and reopen it from the Start menu. If it's still not found, see [Fix your PATH](https://code.claude.com/docs/en/troubleshoot-install#command-not-found-claude-after-installation).
- **`trading` shows as failed, with a 401:** the token doesn't match. Change it as in [Change the token](#change-the-token).
- **`/mcp` doesn't list `trading` at all:** either the session started before you added the server, so start a new one, or you ran `claude mcp add` from a different folder. Run `claude mcp list` from the repository root, and add it again from there if it's missing.
