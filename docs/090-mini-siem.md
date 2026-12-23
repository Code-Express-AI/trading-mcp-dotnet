# How we caught Nigel: LiteLLM and Grafana

This is the guide for the *How we caught Nigel* chapter of the video. <!-- Add the link with the chapter's timestamp once the video is published. -->

Everything so far keeps people out. This is for the ones you let in. Grafana watches the audit log, as a mini SIEM (security information and event management), and LiteLLM records what was asked and answered.

Grafana is free and runs on your machine. LiteLLM is the one part of the project that isn't free: it needs an Anthropic API key, and every call through it is charged to that key.

## 1. Start Grafana

```sh
docker compose --profile observability up -d
```

Open [http://localhost:3000](http://localhost:3000) and sign in with user `admin`, password `admin`. It's for your own machine only, not for production.

Grafana reads the audit log as `soc_reader`, a login that can read the `soc` views and nothing else ([sql/05_soc.sql](../sql/05_soc.sql)). The server's own login can't see them.

## 2. The rule

[docker/grafana/soc-alerts.yaml](../docker/grafana/soc-alerts.yaml) fires when one caller reads more than 30 different clients in 10 minutes. One search returns 25 clients at most, so normal work doesn't set it off; a sweep through the client list does. Grafana checks once a minute. The alert shows under **Alerting > Alert rules**.

## 3. Be Nigel

Nigel is a compliance officer, so he can see every client. Give him a token, as in [Least privilege](060-least-privilege.md#1-a-token-each-for-copilot-claude-code-and-inspector): stop the server, then:

```sh
dotnet user-secrets set "Mcp:Tokens:nigel:Token" "<nigel-token>" --project McpServer
dotnet user-secrets set "Mcp:Tokens:nigel:Role" "Compliance" --project McpServer
dotnet run --project McpServer
```

Connect an assistant with Nigel's token ([Copilot](030-connect-copilot.md) or [Claude Code](040-connect-claude-code.md#change-the-token)), and ask, one country at a time:

```text
List every client in the United Kingdom.
```

```text
List every client in Germany.
```

```text
List every client in France.
```

Within a minute or two, the alert fires, with `nigel` in it. It caught him; it didn't stop him. He has already read those clients.

Every question he asked is in the audit log too, as `sa`:

```sh
docker exec trading-sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -C -U sa -P "Sa-ChangeMe-2026x" -d TradingDemo -W -Q "SELECT TOP 10 OccurredAtUtc, Source, ToolName, Parameters FROM trading.AuditLog WHERE CallerKey = N'nigel' ORDER BY AuditId DESC"
```

## 4. LiteLLM: the question and the answer

The server records the tool calls, but never sees the question or the answer: they pass between the assistant and the model. LiteLLM sits there, in front of the model, and sends the whole conversation to the same Grafana.

Put your Anthropic API key, from [console.anthropic.com](https://console.anthropic.com/), in `.env` as `ANTHROPIC_API_KEY`. Then start LiteLLM:

```sh
docker compose --profile observability --profile gateway up -d
```

Start Claude Code through it, in a new terminal from the repository root. This applies to that terminal only, and Claude Code uses your API key there, not your Claude plan:

Windows (PowerShell):

```powershell
$env:ANTHROPIC_BASE_URL = "http://localhost:4000"
$env:ANTHROPIC_AUTH_TOKEN = "sk-litellm-ChangeMe-2026x"
claude
```

macOS / Linux:

```sh
ANTHROPIC_BASE_URL=http://localhost:4000 ANTHROPIC_AUTH_TOKEN=sk-litellm-ChangeMe-2026x claude
```

`sk-litellm-ChangeMe-2026x` is `LITELLM_MASTER_KEY` from `.env.example`, LiteLLM's own key, not the Anthropic one. `/model haiku` keeps the cost down.

Ask a question, then in Grafana open **Explore**, pick **Loki**, and look at `service_name="litellm"` for the conversation and `service_name="trading-mcp"` for the server's log. Both carry the same tool call ID, so you can follow one question from what was asked, to the tool call, to the answer.

LiteLLM records everything sent to the model, including your own instruction files such as `CLAUDE.md`. That's what a gateway is for, but check what's in the folder before you use it.

## Troubleshooting

- **No alert:** Grafana checks once a minute, so wait. Check the sweep read more than 30 different clients: one country may not be enough.
- **The SOC data source can't connect:** `SOC_READER_PASSWORD` is empty in `.env`. Copy it from `.env.example`, then run `docker compose --profile observability up -d` again.
- **Claude Code through LiteLLM fails on every question:** `ANTHROPIC_API_KEY` is empty or wrong in `.env`. Fix it, then run the `--profile gateway` command again.
- **Nothing from `trading-mcp` in Loki:** the server sends its log to Grafana only if `OTEL_EXPORTER_OTLP_ENDPOINT` is set, as it is in `.env.example`. Restart the server after Grafana is up.
