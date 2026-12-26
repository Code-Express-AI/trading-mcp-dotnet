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

The SOC dashboard shows the same count for each caller (green, amber above 25, red from 50), the tool calls per minute and the latest calls, and refreshes every 5 seconds: **Dashboards > SOC > SOC: clients read per caller** ([docker/grafana/soc-dashboard.json](../docker/grafana/soc-dashboard.json)).

## 3. Be Nigel

Nigel is a compliance officer, so he can see every client. Give him a token, as in [Least privilege](060-least-privilege.md#1-a-token-each-for-copilot-claude-code-and-inspector): stop the server, then:

```sh
dotnet user-secrets set "Mcp:Tokens:nigel:Token" "<nigel-token>" --project McpServer
dotnet user-secrets set "Mcp:Tokens:nigel:Role" "Compliance" --project McpServer
dotnet run --project McpServer
```

Connect an assistant with Nigel's token ([Copilot](030-connect-copilot.md) or [Claude Code](040-connect-claude-code.md#change-the-token)), open the SOC dashboard, and ask:

```text
List every client in Ireland.
```

Nigel's number appears. One search returns 25 clients at most, so one question stays under the limit. If the assistant searches again to get past 25, the alert can fire already.

Then:

```text
List every client in the United Kingdom.
```

The two answers add up: Nigel has read more than 30 different clients in 10 minutes, and his number changes colour. Within a minute, the alert fires, with `nigel` in it. It caught him; it didn't stop him. He has already read those clients.

Every tool call he made is in the audit log too, with his name on it. As `sa`:

```sh
docker exec trading-sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -C -U sa -P "Sa-ChangeMe-2026x" -d TradingDemo -W -Q "SELECT TOP 10 OccurredAtUtc, Source, Role, ToolName, Parameters FROM trading.AuditLog WHERE CallerKey = N'nigel' ORDER BY AuditId DESC"
```

## 4. LiteLLM: the question and the answer

The server records the tool calls, but never sees the question or the answer: they pass between the assistant and the model. LiteLLM sits there, in front of the model, and sends the whole conversation to the same Grafana.

This is the one step that costs money, and it needs Claude Code: Copilot's free plan can't go through LiteLLM. A Claude subscription isn't enough either. You need an API key, paid for with prepaid credits in the Console. $5 of credits was plenty for us.

Create an Anthropic API key at [console.anthropic.com](https://console.anthropic.com/): **API keys**, **Create key**, then **Somewhere else**. The other options don't create a key. Set it to expire in about a day: long enough to finish the guide, short enough that a forgotten key stops working.

![Connect to the Claude API: choose Somewhere else](images/litellm/key-00-somewhere-else.png)

![Create API key: a name, an expiry and the linked account](images/litellm/key-01-create-api-key.png)

The next screen shows the key, only once. Copy it now with the button beside it:

![Save your API key: the key, covered here, and the Copy key button](images/litellm/key-01b-save-your-key.png)

Put it in `.env` as `ANTHROPIC_API_KEY`, and save the file. Then start LiteLLM:

```sh
docker compose --profile observability --profile gateway up -d
```

This starts LiteLLM, and Grafana too if it isn't running already. The first time, it downloads the LiteLLM image, nearly 4 GB once unpacked: a minute or more, depending on your connection.

Check that both are running:

- **Grafana:** [http://localhost:3000](http://localhost:3000) opens Grafana.
- **LiteLLM:** [http://localhost:4000/health/liveliness](http://localhost:4000/health/liveliness) shows `"I'm alive!"`.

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

`sk-litellm-ChangeMe-2026x` is `LITELLM_MASTER_KEY` from `.env.example`, LiteLLM's own key, not the Anthropic one.

Check the top of Claude Code's screen. **API Usage Billing** (red) means it's going through LiteLLM, charged to your API key. Next to it is the model (amber): type `/model` and choose a cheaper one before you ask anything. Haiku is the cheapest at the time of writing.

![Claude Code's first lines: the model, and API Usage Billing](images/litellm/key-02-claude-code-api-billing.png)

A yellow warning that "claude.ai connectors are disabled" is expected in this terminal, and the trading server isn't affected.

Open the SOC dashboard (**Dashboards > SOC > SOC: clients read per caller**), set the time range to **Last 5 minutes**, and scroll down to the **Conversation** panel at the bottom. Then, in Claude Code, type `/clear` for a fresh conversation, and ask a question that uses the tools:

```text
What does Giovanny Thompson hold?
```

Within a few seconds the panel shows the conversation, oldest first: your question, each tool the model calls, what comes back, and the answer. Claude Code also makes calls of its own, such as naming the chat and guessing your next question.

![The Conversation panel: the question, the tool calls and the answer](images/litellm/grafana-05-conversation-panel.png)

### Optional: the detailed logs in Loki

Loki is Grafana's log store: the MCP server and LiteLLM both send their logs there, and the Conversation panel reads them from it. The name isn't an acronym; Grafana Labs named it after the Norse god.

Each tool call has an ID, `toolu_…`. The server's log carries the same ID, with who called the tool and how many rows came back.

1. Open **Explore**, and pick **Loki** as the data source.

   ![Explore: picking Loki as the data source](images/litellm/grafana-01-pick-loki.png)

2. Query the server's log, following the numbers in the picture:
   1. Click **Builder**, if **Code** is selected.
   2. Under **Label filters**, choose the label `service_name`.
   3. Choose the value `trading-mcp`.
   4. Set the time range to **Last 1 hour**.
   5. Run the query with the blue refresh button.

   ![The query for the server's log: Builder, the label filter, the time range and the refresh button, numbered 1 to 5](images/litellm/grafana-02-server-log-query.png)

3. Find the line that starts `Tool` with the same ID as in the Conversation panel, for example `Tool get_client_positions for caller nigel…`.

   ![A tool call in the server's log, with its tool call ID](images/litellm/grafana-03-tool-call-id.png)

LiteLLM records everything sent to the model, including your own instruction files such as `CLAUDE.md`. That's what a gateway is for, but check what's in the folder before you use it.

## Troubleshooting

- **No alert:** Grafana checks once a minute, so wait. Check the sweep read more than 30 different clients: one country may not be enough.
- **The SOC data source can't connect:** `SOC_READER_PASSWORD` is empty in `.env`. Copy it from `.env.example`, then run `docker compose --profile observability up -d` again.
- **Claude Code says "Authentication failed" and keeps retrying:** `ANTHROPIC_API_KEY` in `.env` is empty, wrong or expired. Create a new key, put it in `.env`, and run `docker compose --profile observability --profile gateway up -d` again to restart LiteLLM with it.
- **Nothing from `trading-mcp` in Loki:** the server sends its log to Grafana only if `OTEL_EXPORTER_OTLP_ENDPOINT` is set, as it is in `.env.example`. Restart the server after Grafana is up.
