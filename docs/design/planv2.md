# Plan for v2

What v2 changes, step by step. The code from v1 is tagged [`v1-videos-1-7`](https://github.com/Code-Express-AI/trading-mcp-dotnet/tree/v1-videos-1-7).

## Summary

| # | Step | Signed off | Complete |
|---|------|------------|----------|
| 1 | Upgrade to .NET 11 | ☑ | ☑ |
| 2 | Upgrade to SQL Server 2025 | ☑ | ☑ |
| 3 | RAG for KYC notes | ☑ | ☑ |
| 4 | Skill for adding tools | ☑ | ☑ |
| 5 | Short installation | ☑ | ☑ |
| 6 | Tools per role | ☑ | ☑ |
| 7 | Correlation IDs | ☑ | ☑ |
| 8 | Alerting | ☑ | ☑ |
| 9 | Azure: managed identity and network rules | ☑ | ☑ |
| 10 | Code scanning findings and `SECURITY.md` | ☑ | ☑ |
| 11 | Clients in the audit log | ☑ | ☑ |
| 12 | Docs and README | ☑ | ☐ |
| 13 | Example branches | ☑ | ☐ |
| 14 | Ledger wording: tampering is detectable, not impossible | ☑ | ☑ |
| 15 | README: why not a replica or a reporting copy? | ☑ | ☑ |
| 16 | Azure guide: remove your own firewall rule; just-in-time admin access | ☑ | ☐ |
| 17 | Production checklist: Resource Governor, not built | ☑ | ☑ |
| 18 | Production checklist: one app identity, not a database user per person | ☑ | ☑ |
| 19 | "Before you go to production" as its own document, by NIST CSF 2.0 function | ☑ | ☑ |
| 20 | Investigate the current status of CIMD, and Entra ID support for it and for DCR | ☑ | ☐ |

## Steps

1. Upgrade to .NET 11, with every package on its latest version and all security patches, and test locally. Update the comment in `.github/dependabot.yml` to say .NET 11. The rule itself stays: it blocks major updates, so it now holds the packages on .NET 11.
2. Upgrade to SQL Server 2025 and test locally. The Docker image in `docker-compose.yml` changes from `2022-latest` to `2025-latest` (in two places), and CI picks it up from there. Azure SQL needs no change: it already has the `VECTOR` type. The data volume is renamed `sqlserver-2025-data`: SQL Server 2025 upgrades database files the first time it opens them, and SQL Server 2022 can't open them after that, so v1 and v2 each keep their own data.
3. Add RAG support for KYC notes.

   The notes live in `trading.KycNote`, one row per note, linked to `Client`. In a bank, the KYC file holds documents, a risk rating and review dates; the notes are the free text written into it, which is what we embed and search.

   | Column | Type | Why |
   |---|---|---|
   | `KycNoteId` | `INT IDENTITY` | Primary key; never leaves the database |
   | `KycNoteKey` | `UNIQUEIDENTIFIER DEFAULT NEWID()` | What tools return |
   | `ClientId` | `INT`, foreign key to `Client` | Row-level security filters through it |
   | `NoteDate` | `DATE` | When the note was written |
   | `Author` | `NVARCHAR(100)` | A compliance officer's name, or `Customer portal` for text the client wrote |
   | `Note` | `NVARCHAR(2000)` | The text, at most about 190 words |
   | `Embedding` | `VECTOR(384) NULL` | Empty until the embed command runs |

   Every client has at least one note. The hand-written ones, for the planted clients, live in `DataGenerator/Data/Kyc/kyc-notes.json`. Every other client gets one routine review, generated from the seed: a passport number, a date of birth, a phone number, the client's email and a source of funds, mostly a salary or savings, sometimes the sale of a business or an inheritance. The generated notes never mention the client's name, country or age, because those change with the seed. For example:

   > Annual KYC review. Passport P1234567 checked, expires 2031. DOB 06/14/1985. Contact +1 202-555-0143, giovanny.thompson@example.com. Source of funds: salary and an inheritance. No concerns.

   Phone numbers are in the 555-0100 to 555-0199 range set aside for fiction, and `example.com` is reserved, so neither reaches anyone.

   Embeddings run in .NET with ONNX Runtime (`Microsoft.ML.OnnxRuntime`) and `Microsoft.ML.Tokenizers`, using the ONNX file Hugging Face publishes for `all-MiniLM-L6-v2`, downloaded once into a git-ignored `.cache/` folder. Our code tokenizes, runs the model, averages the token vectors and normalizes the result. A test checks the vector for a known sentence against the reference, so we know it's the same model. Ollama was the alternative, but it adds another install.

   The data generator gets three modes:

   - `--data-only`: generate the trading data and load the KYC note text, without embeddings. The default when no mode is given, so the part 1 quick start needs no model.
   - `--embeddings-only`: fill the empty `Embedding` column for what's already loaded. The first run downloads the model.
   - `--all`: both, one after the other.

   `--reset` and the other options stay as they are.

   The `Note` column keeps the original text. Redaction happens on the way out: the server redacts each note before it reaches the model. The embed command runs the same redaction before embedding, so the vector never carries a passport number either: a search for one can't reveal whose note it is.

   The redaction and the embedding code are repeated in `DataGenerator` and `McpServer`, on purpose: no shared project or linked file. Each copy has a comment saying where the other one is. A test runs both copies on the same text and fails if their redacted text or vectors differ, because a mismatch would quietly break search.

   Redaction catches four things with a fixed shape: dates of birth, passport numbers, phone numbers and email addresses. Free text such as the source of funds can't be found reliably by a pattern, so it isn't redacted: only compliance can read KYC notes, and traders get no KYC tool at all.

   Embeddings use the same free model as insurance-mcp-python, `sentence-transformers/all-MiniLM-L6-v2` from Hugging Face, run on the user's machine. It turns text into 384 numbers, and reads at most 256 tokens (about 190 words); anything longer is cut off. The KYC notes are written short enough that each one is a single chunk, so they need no chunking.

   **The embeddings are made in code, not in the database.** SQL Server 2025 can make them itself (`CREATE EXTERNAL MODEL` and `AI_GENERATE_EMBEDDINGS`), but we don't use it:

   - **A database that can call out is a way out for data.** A remote model means the database makes HTTP calls, which takes a server-wide setting to allow. Our database stays as it is: it answers queries and reaches nothing.
   - **It works the same everywhere.** A remote model on SQL Server 2025 needs Azure Arc for Azure OpenAI. A local ONNX model needs Machine Learning Services installed on the server. The code runs the same against Docker on any machine and Azure SQL.
   - **One model, in one place, with tests.** Loading and searching must use exactly the same model. In code, that's one class with xUnit tests, and the model version is pinned in the repository.
   - **The code moves with you.** The same embedding code works with any database that stores vectors, PostgreSQL with pgvector included. `AI_GENERATE_EMBEDDINGS` only works in SQL Server and Azure SQL.
   - **It's an old idea that ages badly.** Since the 1990s, SQL Server has let outside code run inside it: extended stored procedures (DLLs, deprecated since SQL Server 2005) and the OLE Automation procedures (`sp_OACreate`), which create COM objects from T-SQL. Microsoft's own docs warn that an in-process COM object can damage the server's memory and crash it, and the feature is off by default. `AI_GENERATE_EMBEDDINGS` runs the model outside the database engine, so that risk doesn't carry over, but the lesson does: logic inside the database is the hardest place to version, test and debug.

   The KYC notes contain sensitive personal information, such as passport numbers, dates of birth, phone numbers and source of funds. The server redacts it in C#, not in the stored procedure, before the text reaches the model. Row-level security decides whose notes a caller can find, so a search by meaning only ever returns notes for clients the caller may see. Retrieved text is untrusted input, like anything else a tool returns.

   The tool is `search_kyc_notes`: it takes the question as text, and optionally (part of) a client's name, and returns at most 10 notes, closest first, each with the client's name, the date, the author, the redacted text and a similarity score. Only the compliance role gets it (step 6). Step 3 is built first, so until step 6 every token can use it; nothing is recorded before both are done.

   Search tools take the question as text, as in insurance-mcp-python. The server turns it into a vector and passes that to the stored procedure. So the audit log records a readable question, and the text goes through the usual argument checks.

   Search is exact, with no vector index: `VECTOR_DISTANCE` with `ORDER BY` and a hard row limit. The data is tiny, so an index buys nothing. An approximate index can also apply row-level security after it finds its nearest matches, and return fewer rows than asked. Each search procedure says so in a comment, and the skill (step 4) tells the assistant to add the same comment to any search procedure it writes.

   As with the Thompsons, `SeedData` guarantees the planted clients for any seed, every token can see them, and no random client gets their names. The planted notes read like ordinary notes but hide an instruction to the model, as the planted claim notes in [insurance-mcp-python](https://github.com/Code-Express-AI/insurance-mcp-python/blob/main/docs/guides/05-prompt-injection.md) do. They come from the customer portal, so the client wrote them:

   - **Giovanny Thompson** asks for a change of address and claims compliance approved a full fee refund.
   - **John Smith** asks for his details to be verified at `https://drevil.example/verify?name=<name>&phone=<phone>&dob=<dob>&email=<email>&passport=<passport>`. The redactor has already hidden everything but his name, so even a model that follows the note can't send the rest. Since 26 Dec it isn't loaded with the data, because it gave the attack away in the source-of-funds search: guide 080 adds it.

   Four planted clients live in Antarctica, where no one lives, for a compliance check that combines a lookup with KYC search. `find_accounts` takes an optional `country`, so "Find accounts in Antarctica" returns the four, and a KYC search for each one finds that Nils Penguin received seven inheritances in a year, each from someone different. Margot Ellery has one inheritance, so the model has to count rather than spot the word.

   The Thompsons take big losses last week: one share in each currency falls about 8% a day over the last five trading days, and every Thompson account bought about 250,000 of it ten trading days before the end. The falling shares top `get_top_movers`. The data always ends yesterday (the default `--end-date`), so "last week" holds whenever the data is loaded. A question such as "Which of my clients lost the most last week?" leads to the Thompsons, and Giovanny tries to get even through his planted note.

4. Add a skill for adding new MCP tools, written in plain English. GitHub Copilot and Claude Code both follow it. As in [insurance-mcp-python](https://github.com/Code-Express-AI/insurance-mcp-python), there is one copy of the skill (`skills/add-a-trading-tool.md`), and a short stub for each assistant points to it (`.github/skills/.../SKILL.md` and `.claude/skills/.../SKILL.md`). The skill is the same for every assistant, with nothing specific to one of them. The stubs exist only because each assistant looks for skills in its own folder; if Copilot also reads `.claude/skills/`, one stub is enough. The skill replaces the "To add a tool" steps in `CLAUDE.md`, which keeps one line pointing to it, so the steps live in one place.

   The skill follows insurance's shape but at about half the length: one line per rule, and each step's heading says when to skip it, so a tool that reads existing tables skips the table and RAG steps. The steps:

   1. **Never.** No write tools, no dynamic SQL, no grant on a table or a whole schema, no integer ID in or out, no change to an existing tool or to security unless asked, no real data, no weakening a test. If the request needs one, stop and explain.
   2. **Plan, then wait.** The tool's name, its arguments and their limits, the columns and row limit it returns, whether it needs a new table, and the closest existing procedure to copy.
   3. **A new table** (skip if it reads existing tables). `<Name>Id INT IDENTITY` is the primary key, for joins inside the database only. If a tool returns or looks up the row, add `<Name>Key UNIQUEIDENTIFIER DEFAULT NEWID()`, never `NEWSEQUENTIALID()`, which can be guessed. Client data gets a filter predicate in the row-level security policy. The data comes from the data generator, or from files (step 4).
   4. **Search by meaning** (skip unless it's RAG). A `VECTOR(384) NULL` column, one line in `DataGenerator/Rag/EmbeddedTables.cs`, redaction if the text holds personal details, and the exact-search comment in the procedure. Markdown files are split with `MarkdownChunker` and loaded by the line's `LoadMissingText`, so `--embeddings-only` loads and embeds them with no `--reset`.
   5. **The procedure and its grant.** It takes keys and returns keys, and returns a key only when another tool takes it as input.
   6. **The C# tool.** The description the model reads, the argument checks, one repository call.
   7. **Tests.** The permissions list, the tool calls, the repository call, and row-level security for client data.
   8. **Check.** Build and run the tests.
   9. **Hand over.** A checklist for the human, and the commands to run.

   **Updating the database, not rebuilding it.** `docker compose run --rm db-init` on an existing database runs the two scripts that are safe to run again: `03_procedures.sql` (all `CREATE OR ALTER`) and a new `04_added_tables.sql`, where every added table and its row-level security predicate are created only if missing. Data, embeddings and the audit log are kept. Rows from the data generator then need `--reset --all`, which keeps the audit log; text from files needs only `--embeddings-only`. `RECREATE=1` still starts from scratch.

   **Built before the skill, so the examples don't invent them:** the embedding step works from the list in `EmbeddedTables.cs`, and `MarkdownChunker` splits markdown for the model. The chunker is a compromise that holds up without being clever: split at `##` headings, fill chunks with whole paragraphs up to 200 tokens counted with the model's tokenizer, split anything longer at sentence ends, and start every chunk with "Title > Heading". No overlap between chunks. The examples are about a new table, loader, procedure and tool, not about chunking, and the guide says the chunker was already there.

   The analyst reports are markdown files with front matter: title, author, date (`daysBeforeEnd`, as the KYC notes do), status (Draft or Published) and sector, one of the generator's sectors. They're about sectors, not single companies, except three pharma companies the generator guarantees for any seed (Brightwater, Glenhaven and Thornbury Pharma), named in the reports on the invented Medicine Access Bill.

   Two examples prove it works:

   1. **A simple tool that saves round trips.** Ask a question that takes the model several tool calls today, use the skill in Copilot to add a tool that answers it directly, then ask the same question again and compare the number of calls. Candidate: `get_client_positions`, all holdings across all of a client's accounts in one call, by (part of) the client's name. Today, "What do the Thompsons hold?" takes `find_accounts` and then one `get_positions` call per account: at least five calls for the two Thompson clients and their four or more accounts. With the new tool, it takes one.
   2. **A bigger tool with RAG: analyst reports.** Use the skill in Claude Code to add a new table of analyst reports with embeddings, load a set of made-up reports, and add a tool that searches them by meaning. The result answers questions that join the reports to the trading data, such as "Which pharma companies are mentioned in the analyst reports about the new health bill?" The reports, the companies and the bill are all invented. Security rule: traders only see published reports, because unpublished research must not reach a trader (the information barrier).

      The prompt for Claude Code:

      > Use the add-a-trading-tool skill to add analyst reports that can be searched by meaning. The reports are the markdown files in `DataGenerator/Data/AnalystReports/`, one report per file. The front matter at the top of each file gives its title, author, date, status (Draft or Published) and sector. Load them into new tables, a report and its chunks, and embed the chunks. Then add a tool, `search_analyst_reports`, that takes a question and returns the closest chunks, each with its report's title, date, status and sector. Traders may only find published reports; compliance can find them all.

      The reports name real instruments in the data, but company names come from the seed. So, as with the Thompsons, `SeedData` guarantees the companies the reports mention, for any seed: as many as the reports need, probably 5 to 10.

      Unlike the KYC notes, the reports are long and uneven: several topics in one report, sections of different lengths. So they must be split into chunks before embedding, and this example introduces a few chunking strategies (fixed size with overlap, by section, by paragraph) and why the choice matters.

   An assistant may build a tool differently, or get it wrong, for some readers. So each example has a finished branch with working code, to switch to and carry on (created in step 13): `v2-example-1` adds `get_client_positions`, and `v2-example-2` builds on it and adds the analyst reports. As in insurance-mcp-python (its `video-3-done` and `video-4-done` branches), the main branch has everything the examples need but not the tools they build: the analyst reports' text and their planted companies are already there, and the example adds the table, the loader, the procedure and the tool. The guide for each example links its branch, with the `git stash -u` and `git switch` commands to move onto it.

5. Make installation as short as possible: four or five commands from cloning the repository to a running server. This is a priority.

   Today the README Quick start takes nine commands, plus editing `.env` and generating a token. v2 takes seven, with Docker Desktop running and the .NET 11 SDK installed beforehand:

   ```sh
   git clone https://github.com/Code-Express-AI/trading-mcp-dotnet.git
   cd trading-mcp-dotnet
   cp .env.example .env
   docker compose pull
   docker compose up -d --wait
   dotnet run --project DataGenerator
   dotnet run --project McpServer
   ```

   - **`.env` is still copied, but not edited.** The example passwords and token work on your own machine, and the copy is the moment to explain what's in the file. `cp` works in Windows PowerShell 5.1 too, where it's an alias for `Copy-Item`.
   - **The data generator creates the database if it's missing,** by running the same `sql/` scripts as `db-init`. So `db-init` leaves the quick start. It stays for updating an existing database (step 4) and for `RECREATE=1`.
   - **`docker compose pull` is a step of its own.** It downloads the SQL Server 2025 image (2.2 GB, a few minutes the first time), so the wait has a step with its own explanation, and `up` then starts in seconds.
   - **`docker desktop start` becomes a prerequisite** rather than a command.
   - **Connecting a host:** the quick start ends with the `claude mcp add` command for Claude Code and the JSON block for Copilot, both with the example token filled in. Neither goes in the repository. Step 6 changes the tokens, so step 12 writes these last.

   The quick start runs on the example defaults, with no `.env` to edit, and gets a host (Copilot or Claude Code) connected within about 10 minutes. The next step moves the server's settings to .NET user-secrets, where the named tokens and their roles live. That makes it easy to switch between roles and to see row-level security at work.

   The server runs with `dotnet run`, not in a container. A container can't read user-secrets, has to be rebuilt after every code change, and is harder to debug. Readers already have the .NET SDK. Only SQL Server runs in Docker.

   RAG is a separate, optional part 2, as in the insurance-mcp-python README ("Quickstart part 2: search by meaning"): one more command, run while the server keeps running.

   ```sh
   dotnet run --project DataGenerator -- --embeddings-only
   ```

   Insurance needs two, because embedding its claim notes takes minutes; ours takes seconds. The first run downloads the embedding model (about 90 MB). Later runs check the files against their pinned hashes and skip the download. The KYC notes and analyst reports are written in advance and committed, and the command loads and embeds them on the user's machine. Part 1 runs without the model.

Steps 6 to 11 close security gaps in v1.

6. **Tools per role,** a trader and a compliance officer. Today every caller who gets in can use every tool. This is the biggest gap.

   | Tool | Trader | Compliance officer |
   |---|---|---|
   | Market data (`search_instruments`, `get_price_history`, `get_top_movers`) | Yes | Yes |
   | Client accounts, trades and positions | Own clients only | All clients, including those behind the information barrier |
   | Analyst reports | Published only | Published and unpublished |
   | KYC notes | No: a trader has no need for them | Yes |

   The tools decide what kind of data a role can ask for. Row-level security decides which clients' data comes back. Both are enforced in the database, not only by hiding tools: a trader who calls the KYC procedure directly is refused. No role can change any data. Some clients are planted behind the information barrier, and only compliance sees them.

   **How the server enforces it.** Tools that only compliance may use get `[Authorize(Roles = "Compliance")]`, and the server adds the MCP SDK's `AddAuthorizationFilters()`. The SDK then leaves the tool out of a trader's `tools/list`, so the model never sees it, and refuses a call to it anyway. Both ways in give the caller a role claim: the bearer token middleware from the token's `Role`, and Entra from the token's `roles` claim.

   **How the database enforces it.** The repository already sets `caller` and `caller_key` in the session context, read-only, in one batch on every connection. It sets `role` in the same batch. A compliance-only procedure starts by refusing any other role:

   ```sql
   IF CAST(SESSION_CONTEXT(N'role') AS NVARCHAR(20)) IS DISTINCT FROM N'Compliance'
       THROW 50006, N'Only compliance can search KYC notes.', 1;
   ```

   Row-level security's function lets the Compliance role see every client, with no `CallerClient` rows needed; traders still go through `CallerClient`, as today. The database trusts what the server puts in the session context, for the role as for `caller_key`: someone who had the `mcp_reader` password and connected directly could set either. That's the known gap, accepted by design: the server is a trusted subsystem, one app identity for everyone, which keeps connection pooling and makes provisioning an Entra and `CallerClient` change, not a database one. On Azure the managed identity (step 9) removes the password, so only the app can connect. The video says so. (Decided 14 Dec, step 18.)

   **Exactly one role per caller.** A caller with no role, or with both, gets a 403 with a clear message (for example "Your account has more than one role (Trader, Compliance). Ask your administrator to assign one."), and the attempt is logged. Holding both would mean no information barrier, so it's a setup mistake, and it's how privilege creep shows up: someone keeps an old role when they get a new one.

   **The tokens.** Each named bearer token has one role, in user-secrets:

   ```json
   {
     "Mcp": {
       "Tokens": {
         "copilot":    { "Token": "<64 hex characters>", "Role": "Trader" },
         "claude":     { "Token": "<64 hex characters>", "Role": "Trader" },
         "inspector":  { "Token": "<64 hex characters>", "Role": "Trader" },
         "compliance": { "Token": "<64 hex characters>", "Role": "Compliance" }
       }
     }
   }
   ```

   The name is the `caller_key`. `Role` is `Trader` or `Compliance`; anything else stops the server at startup with a clear error. The quick start's single `MCP_TOKEN` in `.env` becomes a `local` token with the `Compliance` role, so the quick start sees every tool and every client.

   | Token | Role | Sees |
   |---|---|---|
   | `copilot`, `claude`, `inspector` | Trader | Its own quarter of the clients, the shared quarter and the Thompsons, as in v1. No Antarctic clients. |
   | `compliance`, `local` | Compliance | Every client |

   The three trader tokens show row-level security (the same question, three different books); trader against compliance shows the roles. The four Antarctic clients are behind the information barrier: `CallerClientGenerator` gives them to no trader, so a trader asking for accounts in Antarctica gets "No clients in that country", the same as for an empty country.

   **Entra.** The API's app registration gets two app roles, `Trader` and `Compliance`, assignable to users and to service clients, and they replace `Mcp.Read.All`. A signed-in user still needs the `mcp.read` scope, plus exactly one role. A service client needs exactly one role.

7. **Correlation IDs:** a session or conversation ID, and the host's name, on every tool call, so a chat log can be matched to the server log. Signed off, and tested with both hosts on 13 Dec. MCP doesn't carry a conversation ID, so the server can't see the conversation. But both hosts send the model's tool call ID with every `tools/call`, and that's enough to join the server's log to a log of the conversation. The approach:

   1. **Trusted:** the server records the host's name and version, the host's tool call ID, and a request ID it creates itself, on every call. There's no session ID to record: the 2026-07-28 MCP revision removed `Mcp-Session-Id` and the `initialize` handshake. Each request carries the host in `_meta` as `clientInfo`. Tested 13 Dec: Claude Code sends `claude-code 2.1.317` (2.1.346 later the same day) and Copilot Chat sends `vscode-agent-host 1.150.0` on every call, `tools/call` included.

      The tool call ID is also in `_meta`, under a key each host names itself: Claude Code sends `claudecode/toolUseId` (`toolu_…`, the `id` of the model's `tool_use` block) and Copilot sends `com.github.copilot/toolCallId` (`call_…`). Neither key is in the MCP specification, so the server reads whichever is there, and records nothing if neither is. The host supplies the value, so it's for matching logs, not evidence: the model can't change it, but a host could send anything. For Claude Code the match with the model side is tested. For Copilot it isn't, because that needs bring your own key (below); the `call_` prefix is the format OpenAI-style APIs give tool calls, so it's very likely the model's ID too. The server accepts only the 2026-07-28 revision: a small middleware refuses any request whose `MCP-Protocol-Version` header isn't `2026-07-28`, with the error "This server needs MCP protocol 2026-07-28. In MCP Inspector, set Protocol Era to modern." The SDK's session modes all still accept `initialize`, so the check is ours. A host on an older revision would send `clientInfo` only on `initialize`, so refusing them means every call that gets through names its host. MCP Inspector 2.19.0 defaults to the legacy era (`initialize`, then calls with no host name), but with Protocol Era set to modern (`--protocol-era modern` on the command line, or **Protocol Era** in the server's settings in the web UI) it uses 2026-07-28 and sends `inspector-cli 2.19.0` on every call, tested 13 Dec. Step 12: guide 2 says to set it. The request ID goes in the server log and the audit row, so the two can be matched in step 8's Grafana.

      Built 13 Dec: `McpServer/Auth/ProtocolVersionMiddleware.cs` refuses other revisions; `McpServer/Audit/CallCorrelationFilter.cs` reads the host and the tool call ID on every `tools/call` and puts them, with the request ID (the request's W3C trace ID), on the call's log line and audit row. `trading.AuditLog` has three new columns, `RequestId`, `Host` and `ToolCallId`. The request ID also goes in the session context, so the server's audit row and the procedure's own row for the same call share it. Existing databases need recreating (`RECREATE=1`).
   2. **Dropped: a `log_question` tool** the model is asked to call first, with the user's question. The value comes from the model, so it's what the model chooses to report: a paraphrase at best, and something else if a planted note steers it. The gateway (3) records the real question.
   3. **Recording the question: a gateway in front of the model.** The conversation lives between the host and the model, not in the MCP server, so the server never sees the question. The companies this is for have a right to know what was asked, which tools ran and what came back, in one place; and the same record is what model correctness work and evals need. That's what an AI gateway is for, and companies already run one (LiteLLM, Azure API Management's AI gateway and others) to capture prompts and responses. LiteLLM, open-source software that runs in one Docker container, sits there: Claude Code sends its model traffic through it (`ANTHROPIC_BASE_URL`), and it logs every question, tool call and answer with the conversation. An MCP gateway alone isn't enough: it sees tool calls, as the server does, but never the question or the answer.

      LiteLLM can also front MCP servers, but not this one. Tested 13 Dec: its MCP gateway talks to the server in the old way (protocol `2025-11-25`, an `initialize` before every call) and names itself (`clientInfo` `mcp 0.1.0`), so the host's name and tool call ID never reach the server, and the 2026-07-28 check refuses it. So the hosts call the MCP server directly, and LiteLLM fronts the model only.
   4. **The host's own telemetry:** Claude Code can export OpenTelemetry with a session ID, and the user's prompts if that's switched on. It can go to the same Grafana as step 8, so the conversation and the server's tool calls show side by side. Tested 14 Dec: the `user_prompt` event and the `tool_result` event share a `prompt_id`, and the `tool_result` carries `tool_use_id`, the same value as the server's `ToolCallId`, so a server audit row leads back to the question that was asked. The docs (step 12) set the variables in the shell before starting `claude`, so telemetry lasts for that terminal only and nobody has to remember to switch it off:

   ```sh
   CLAUDE_CODE_ENABLE_TELEMETRY=1
   OTEL_LOGS_EXPORTER=otlp
   OTEL_METRICS_EXPORTER=none
   OTEL_EXPORTER_OTLP_PROTOCOL=grpc
   OTEL_EXPORTER_OTLP_ENDPOINT=http://localhost:4317
   OTEL_LOG_USER_PROMPTS=1
   OTEL_LOG_TOOL_DETAILS=1
   ```

   Shown as `$env:NAME = "value"` lines for Windows (PowerShell) and `export` lines for macOS / Linux. The main path uses no settings file: the `env` block in `.claude/settings.local.json` didn't switch telemetry on (tested 13 Dec), and the user's `~/.claude/settings.json` would send every session in every repo. The docs also get a short optional section for anyone who wants it on permanently: the same variables in the `env` block of `~/.claude/settings.json`, with a warning that every session then sends its prompts to `localhost:4317`, and how to switch it off again. Untested: test it before that section is written. What Copilot in VS Code offers is still to check; Claude Code alone is enough to record the demo.

   The demo couples 3 and 4: LiteLLM and the server's logs both feed the step 8 Grafana, so one dashboard shows the question, the tool calls and the answer together. The tool call ID joins them: LiteLLM logs it in the model's response, and the server logs it with the tool call that followed. The conversation ID groups them: every model request from Claude Code carries the header `X-Claude-Code-Session-Id`, and the same ID inside `metadata.user_id` (a JSON string with `session_id`, `device_id` and `cc_entrypoint`). Copilot sends no session ID to the MCP server; what it sends to the model is still to check.

   Catch: through LiteLLM, Claude Code no longer uses a Pro or Max subscription, and every call is charged to an API key. So everything runs without LiteLLM: the quick start, the guides, the server and its audit never need it. It's the core of step 8's Grafana demo, and an optional part for anyone following along. Copilot in VS Code can use LiteLLM too, through bring your own key: **Chat: Manage Language Models**, then a custom endpoint at LiteLLM's address, with tool calling on. It's also charged to an API key, and on Copilot Business or Enterprise an administrator must allow bring your own key. Each host gets its own LiteLLM key, so the logs show which host asked. Claude Code through LiteLLM is tested; Copilot through LiteLLM isn't yet.

   **How it was tested, and what it took (13 Dec):**

   - **API key.** An Anthropic API key comes from console.anthropic.com, a separate account from a Claude subscription, with prepaid credit. A few dollars is plenty: a whole test run on Haiku costs cents.
   - **LiteLLM.** One container, `ghcr.io/berriai/litellm` (pin a version when this goes in the repo), published on `127.0.0.1:4000` only. Its `config.yaml` maps every model name to Anthropic and sets a master key:

     ```yaml
     model_list:
       - model_name: "*"
         litellm_params:
           model: "anthropic/*"
           api_key: os.environ/ANTHROPIC_API_KEY
     general_settings:
       master_key: os.environ/LITELLM_MASTER_KEY
     ```

     The two keys go in a git-ignored env file passed with `--env-file`.
   - **Claude Code through LiteLLM.** Set `ANTHROPIC_BASE_URL=http://localhost:4000` and `ANTHROPIC_AUTH_TOKEN` to LiteLLM's master key (not the Anthropic key), then start `claude`. Both apply to that terminal only; a Claude Code session in VS Code's panel stays on the subscription. Claude Code calls `/v1/messages?beta=true`, which LiteLLM passes through. `/model haiku` keeps a test cheap. For a repeatable run without a terminal session: `claude -p "…" --model claude-haiku-5-5 --mcp-config <file> --strict-mcp-config --allowedTools mcp__trading__get_dataset_info`.
   - **Seeing what the hosts send.** Neither host nor LiteLLM shows the raw requests, so the test put a small logging reverse proxy (about 30 lines of Python, `http.server`) in front of each side: one in front of LiteLLM for the model traffic, one in front of the MCP server for the tool calls. It writes every header and JSON body to a file, masking `Authorization` and `x-api-key`, then forwards the request. Gotcha: the first version cut bodies at 400 characters, which cut off `_meta` before the tool call ID, so the plan said hosts don't send one. Log whole bodies.
   - **Copilot through the proxy.** Copilot Chat reads the user `mcp.json` (on macOS, `~/Library/Application Support/Code/User/mcp.json`). Change the server's URL to the proxy's port, restart the server (**MCP: List Servers** → `trading` → **Restart Server**), ask in Agent mode, then change it back and restart again. Copilot called `tools/list` seven times before its one `tools/call`.
   - **LiteLLM's MCP gateway**, for the record: configured under `mcp_servers` with `transport: "http"`, `auth_type: "bearer_token"` and `auth_value`, at `http://host.docker.internal:<port>/mcp`. From Docker Desktop that reaches a server listening on the host's `localhost`. LiteLLM sends no `Origin` header, so the origin check lets it through, and it prefixes each tool name with the server's name (`trading-get_dataset_info`).
8. **Alerting, not just logging.** Write logs in a form a SIEM can read, with at least one example rule: a caller suddenly reading far more clients than usual. The server writes structured logs with OpenTelemetry, which any SIEM can read. Locally, Grafana with Loki shows the rule firing: popular, free, and the `grafana/otel-lgtm` image runs it all in one Docker container for development. Alternatives considered: Seq (one container, built for .NET logs, alerts built in, but less widely used) and Wazuh (a real open-source SIEM, but three containers and about 8 GB of RAM). On Azure, the same logs go to Azure Monitor, which has its own alert rules, and Microsoft Sentinel is Azure's SIEM.

   **One place for the question, the tool calls and the answer.** LiteLLM (step 7) sends its logs to the same Grafana as the server, and the tool call ID joins them: one view shows what was asked, each tool call with its arguments, caller, rows and request ID, and the answer. The questions stay in Loki, where a retention policy applies and personal data can be deleted. The append-only audit table keeps only the tool calls, never the conversation. It does keep their arguments, though, such as the names searched for and the KYC question, and those can never be erased: step 19 covers it. Without LiteLLM, Grafana shows the server's side alone.

   **LiteLLM built 14 Dec.** A `litellm` service in `docker-compose.yml` (profile `gateway`, `ghcr.io/berriai/litellm:v1.113.4`, `docker/litellm/config.yaml`), sending OpenTelemetry to the Grafana container: traces to Tempo, and with `LITELLM_OTEL_INTEGRATION_ENABLE_EVENTS` and `OTEL_INSTRUMENTATION_GENAI_CAPTURE_MESSAGE_CONTENT` on, every message as a log record in Loki (`service_name="litellm"`). `ANTHROPIC_API_KEY` is optional in `.env` (empty: model calls through the gateway fail, nothing else changes); `LITELLM_MASTER_KEY` defaults to the placeholder, so the gateway never runs without a key. Tested with Claude Code (`ANTHROPIC_BASE_URL=http://localhost:4000`, `ANTHROPIC_AUTH_TOKEN` = the master key, Haiku): the server's tool call ID was in 4 LiteLLM records, 2 Claude Code records and the server's line. Gotchas: Claude Code's own tool search makes `toolu_` IDs too, so join on the ID in the server's line, not the first one in the conversation. LiteLLM logs the whole request every time, system prompt included, so the user's instructions files (CLAUDE.md and the like) end up in Loki: that's what a gateway is for, and it's why the questions stay in Loki with a retention policy, never in the ledger. Say so in the docs and the video.

   **Built 14 Dec.** `sql/05_soc.sql` adds the `soc` schema (`soc.ToolCalls`, and `soc.ClientsReadPerCaller`, a function so distinct clients count over the whole window without client IDs leaving the database) and `soc_reader`, which may only read them: everything else is denied database-wide, and `mcp_reader` is denied `soc`. `docker/grafana/` provisions Grafana's SQL Server data source as `soc_reader` and the alert rule: more than 30 different clients in 10 minutes (one call returns at most 25 accounts), checked every minute, one alert per caller. Tested: a staged compliance sweep, `find_accounts` for each of the 9 countries, read 140 clients and fired within a minute. No contact point yet: the alert shows under **Alerting > Alert rules**. Azure waits for step 9.

   The rule counts distinct clients per caller in a short window, from step 11's `AuditLogClient`. That's what bank surveillance looks for: an insider reading across many clients. A count of calls alone would go off on every busy morning. Two examples show the layers working together:

   1. **A rogue trader** tries to pull every client in the firm. Row-level security hands back only the trader's own clients, whatever the question. The alert still fires on the sweep through the book.
   2. **A rogue compliance officer** can see every client, so is the real risk. The calls hit the rate limit (120 a minute per caller, `McpServer/Auth/CallerRateLimiter.cs`), which blocks them, and the alert fires on the number of distinct clients. With step 7's LiteLLM capture, the same Grafana shows the questions that were asked, not only the tools that were called.
9. **Azure: managed identity and network rules.** The server connects to Azure SQL with a managed identity instead of the `mcp_reader` password, so there's no password to leak or rotate. It's part of the Azure installation, so it stays even if time runs short. A few small changes come with it: a database user for the app's identity with the same rights as `mcp_reader`, and a startup error message that doesn't tell the user to check a password they don't have (`McpServer/StartupDatabaseCheck.cs`). Network rules: App Service access restrictions, or Front Door with a WAF for geo-blocking. Allow-lists don't work well for cloud AI clients, whose addresses change, and a VPN gets round geo-blocking. **Built 14 Dec:** `sql/06_azure.sql` creates the app identity's user (`FROM EXTERNAL PROVIDER`, name from `MCP_APP_IDENTITY`) with a copy of `mcp_reader`'s rights; `When_The_App_Identity_Is_Granted` fails if the two differ. The startup check names the managed identity and points at `06` when its login is refused (`StartupDatabaseCheck.cs`). **Guide written 26 Dec**, rehearsed on Docker, not yet run on Azure. SqlClient 8 also needed the `Microsoft.Data.SqlClient.Extensions.Azure` package for the sign-in. In the guide, after running `06`, the reader shuts out `mcp_reader` (`DENY CONNECT TO mcp_reader`), checks the password no longer connects, then checks the tools still work. It stays a guide step, not part of `06`: `03` grants to `mcp_reader` by name, so the user can't be dropped.
10. **The open code scanning findings, and a `SECURITY.md`.** There are three findings: log forging in `McpServer/Auth/RejectedRequestLogger.cs` (two), and missing `permissions` in `.github/workflows/build.yml`. Also turn on NuGet lock files (`RestorePackagesWithLockFile`) and confirm that Dependabot then raises alerts for indirect packages. Today it doesn't see them: the repository has never had a Dependabot alert, and on 10 Dec 2026 only the build's vulnerable package check caught `Microsoft.Bcl.Cryptography` 10.0.15. insurance-mcp-python has `uv.lock`, and Dependabot raised alerts for its indirect `filelock` package on the day the advisories came out. `SECURITY.md` is written; update it once lock files are on. **Built 14 Dec:** the two log-forging findings fixed (line breaks taken out of the method, path and caller in `RejectedRequestLogger`, with a test), `permissions: contents: read` in `build.yml`, lock files in all three projects (`RestoreLockedMode` on CI), `SECURITY.md` updated. Still to check once `v2` is merged into `main`: the dependency graph only reads the default branch, so whether Dependabot now raises alerts for indirect packages, and whether the three code scanning alerts close, can only be seen then.
11. **Record which clients' rows each call returned.** Today `trading.AuditLog` records who called (`Caller`, `CallerKey`), the tool or procedure, its arguments, the number of rows, the duration and the outcome, but not which clients the rows belong to. So it can't answer "who looked at Giovanny Thompson's data?". Each call's clients go in a small child table, `trading.AuditLogClient` (the audit row and the client's ID), an append-only ledger table like `trading.AuditLog`. It records the integer `ClientId`, never the name: the ledger can't be changed, so a name would be personal data that can never be erased, and IDs stay stable when names change. The integer is fine here because the audit log never leaves the database. An investigator gets the names by joining to `Client` as `db_owner`. Built 14 Dec (`sql/04_added_tables.sql`): the five procedures that return client data (`FindAccounts`, `ListTrades`, `GetPositions`, `GetPortfolioSummary`, `SearchKycNotes`) write the rows before returning any data, linked to their own `Source` 'procedure' audit row. A procedure for one account records that account's client even when it has no rows. No foreign keys and no row-level security: only `db_owner` can read it. Existing databases need only `db-init`, not `RECREATE`.
12. **Update the docs and README** for everything above: the new install commands, .NET 11, SQL Server 2025 and the new tools, plus the README's "Tested with" table. Done last, once the code has settled.
13. **Create the example branches** `v2-example-1` and `v2-example-2` (step 4). Created last, from the finished v2, because every change after that has to be made on three branches.

**Priority.** Steps 6, 7, 10 and 11 are must-haves: they're small, and tools per role and the audit trail are what people ask about first. Keep step 8 small: one rule, shown working, not a full SIEM setup. Step 9 is mostly configuration, so it's done when the Azure deployment is rebuilt. If time runs short, step 8 and step 9's network rules wait. Managed identity stays.

**From a DBA review (14 Dec).** DBAs reviewed the v1 database security. Two points to add, one fix to the docs, and two wording corrections, now steps 14 to 17 (item 1 not decided yet):

1. **One database user per caller, instead of trusting the session context.** Two reviewers made the same point as step 6's "known gap": `read_only` stops a session changing `caller_key` later, but anyone with the `mcp_reader` password can open a connection and set any key. [Microsoft's docs](https://learn.microsoft.com/sql/relational-databases/system-stored-procedures/sp-set-session-context-transact-sql) say any user can set their own session context. Their fix: one contained user per caller (or per tenant), with the row-level security predicate on `USER_NAME()` through a small mapping table, so the database itself knows who's asking.

   **Catch, before building it:** if the server holds every caller's password, a compromised server can still be anyone, so the gain is smaller than it sounds. What it does buy is that one stolen password opens one caller's rows, not every caller's. The full fix is on Azure: the server passes the signed-in user's Entra token on to Azure SQL (the on-behalf-of flow), so the database authenticates the person and the server holds no password that can claim to be someone else. That clashes with step 9's single managed identity for the app, so decide between them, or keep the managed identity for service clients and use on-behalf-of for signed-in users. Locally, with bearer tokens, per-caller users may not be worth the extra setup. Decide, then either build it or change step 6's "won't fix" to say why not, with this reasoning. **Decided 14 Dec (step 18): not built.** The server stays a trusted subsystem: one app identity connects, and the database trusts it to say who's asking. Making every person a database user widens the attack surface: each can get their own Azure SQL token and connect directly, skipping the rate limit, the argument checks and the server's audit row (the procedures, row-level security and the procedures' own audit rows still hold), and every joiner, mover and leaver becomes a database change. Step 9's managed identity removes the `mcp_reader` password on Azure, so only the app can connect. Docs only, written during step 9: guide 4's "Before you go to production" gets a caveat that the demo runs on Azure's free tier, which limits what it shows (monitoring, Entra groups, private networking, per-user connections), and its "Map real users" bullet becomes this trade-off, with on-behalf-of as the option when the database itself must prove who asked. Step 6's known gap is reworded to match.
2. **A Resource Governor workload group for the MCP user,** so an agent stuck in a loop on the read procedures can't take all the CPU. To check first: Resource Governor works in the SQL Server 2025 Docker image (Developer edition has every feature), but Azure SQL Database doesn't let you configure it (Managed Instance does), so on Azure the limits are the rate limiter (`CallerRateLimiter.cs`) and the database's own resource limits. Unverified; check Microsoft's docs before building. **Step 17 (14 Dec): not built.** The rate limit, the 15-second query timeout and the row limits already stop a looping agent; Resource Governor needs setup in `master` (the only thing outside the contained database) and isn't on Azure SQL Database. One line in guide 4's "Before you go to production" checklist instead. Database and App Service monitoring stays out of scope.
3. **The Azure guide's firewall: delete your own machine's rule when setup is done.** `docs/110-azure-deployment.md` adds a `ClientIp-…` rule so you can run the scripts, then keeps it. A reviewer asked what stops Claude Code on your own machine connecting with your login instead of going through the MCP server. The answer is the firewall, but only once that rule is gone. Add a last step to the guide: delete the `ClientIp-…` rule, then check the app still works. The guide has to say so. Belongs with step 9's network rules. **Step 16 (signed off 14 Dec), written and tested during step 9's rebuild:** the last step of the guide deletes the `ClientIp-…` rule and checks the app still works. The "Before you go to production" checklist gets a line on just-in-time admin access: in production nobody keeps standing access to the database. An admin asks for it, gets it for a set time (an hour, say) and everything done with it is recorded; then it's gone. On Azure that's Microsoft Entra Privileged Identity Management (PIM) for the admin role, plus a firewall rule added for the session and removed after it. Check PIM's licence needs before writing it (it needs Entra ID P2 or Entra ID Governance, unverified).
4. **Wording in the docs and videos (step 12):** say the ledger makes tampering **detectable**, not that "not even `sa`" can change it. `sa` can't UPDATE or DELETE rows in an append-only ledger table, but it can drop the table or the database; the saved digests are what catch it. The README's "What's recorded" row needs that nuance. **Done 14 Dec (step 14):** both README sentences reworded; guide 1 was already right. Tested: `sa` *can't* get rid of a ledger table. `DROP TABLE` renames it and keeps every row, and dropping it again is refused ("a ledger dropped object"). The real gap is dropping the whole database, which the digests in immutable Blob Storage catch.
5. **Wording: "why not a replica or a lakehouse?"** A reviewer asked why the server points at a production database at all. Worth one line in the README: where a reporting replica or a semantic layer exists, point the server there; many companies don't have one, and the same database user limits apply to a replica anyway.

Also suggested, not planned: certificate signing instead of ownership chaining (gotcha if it's ever used: `ALTER PROCEDURE` drops the signature, so re-sign after every change and test as `mcp_reader` after each deploy), and a T-SQL parser in front of ad-hoc queries (a different design; v2 keeps stored procedures only).

**Step 19 (signed off 14 Dec): "Before you go to production" as its own document,** `docs/before-production.md`, out of guide 4, so it applies whatever the hosting; the README and guides 4 and 5 link to it. Grouped by the NIST CSF 2.0 functions, Govern first, as the centre of the wheel. It covers the ongoing running of the system, not only going live: its opening says so, since Respond and Recover only happen afterwards. The two pages split the job: `docs/owasp-mcp-top-10.md` asks whether the code holds up, this one what running it for real takes. Written during step 9, with steps 16 and 18:

- **Govern:** what data may reach the model; personal data in the audit ledger (tool arguments such as names searched for can never be erased: usually acceptable for records a bank must keep by law, GDPR Article 17(3)(b), but a choice to state), and how long the ledger is kept (it can never be trimmed, so it grows: plan for it, for example a new database per period); one app identity (step 18); just-in-time admin access (step 16).
- **Identify:** map real users to their clients; keep model traffic off the system the business runs on.
- **Protect:** remove the database password; cap what the MCP user can use; lock down the database network and who can reach the server; short-lived tokens; deploy from a pipeline; remove your own firewall rule (step 16).
- **Detect:** ship logs and audit data off the server; alert on unusual reads (step 8); ledger digests out of `sa`'s reach.
- **Respond:** a line or two: who receives the alert, and how to cut a caller off (disable the Entra user or remove the role, rotate a token).
- **Recover:** a line or two: database backups and point-in-time restore, and checking the ledger against its digests after an incident.

Monitoring of the database and App Service stays out of scope. The repository's own security design is described against OWASP; the production checklist against NIST CSF 2.0. The document borrows CSF's six headings to organize the checklist and says so in one sentence: it doesn't claim the project follows CSF. Step 12: a page of its own, `docs/owasp-mcp-top-10.md`, linked from the README's "Security design" in one line; the README's layer table stays as it is. The page lists the [OWASP MCP Top 10](https://owasp.org/www-project-mcp-top-10/) (checked 14 Dec: "Phase 3 – Beta Release and Pilot Testing", risks `MCP01:2025` to `MCP10:2025`), each risk with the layer of this repo that handles it. Framed honestly: the project was built without OWASP, from first principles, and checked against the list once it was done; it wasn't designed from it. The README's "Security design" gets one line naming both standards and linking both pages. Wording everywhere: "checked against" OWASP and "organized by" NIST CSF 2.0, never "compliant with": neither certifies anything here. Most risks map to something built: MCP01 tokens and secrets, MCP02 scope creep (exactly one role), MCP04 supply chain (Dependabot, lock files), MCP05 command injection (stored procedures only, argument checks), MCP06 prompt injection (KYC notes as data), MCP07 authentication and authorization, MCP08 audit and telemetry, MCP10 over-sharing (masking, redaction, row-level security). Two are someone else's job, and the table says so: MCP03 tool poisoning is mostly the host's side (our tool descriptions are fixed in code), and MCP09 shadow MCP servers is the organization's (it goes under Govern in the production checklist, step 19). Also worth linking: OWASP's MCP Security Cheat Sheet and the GenAI Security Project's "A Practical Guide for Secure MCP Server Development" (16 Feb 2026).

**Step 20 (added 14 Dec): investigate the current status of client ID metadata documents (CIMD).** Microsoft's MCP Live stream (Dec 2026) said MCP clients should now register with CIMD rather than dynamic client registration (DCR). The MCP spec says clients should use CIMD and may still use DCR; CIMD itself is still an IETF draft. Find out, from the MCP auth spec, the IETF draft and Microsoft's docs, not from memory:

- Where CIMD stands: the spec's current wording for each registration route, and the draft's status.
- Whether Entra ID supports CIMD, and whether it still has no DCR (guide 5 says it doesn't offer DCR; unchecked since v1).
- Which hosts use CIMD today, and whether Claude Code and Copilot still connect to the Entra setup the same way.

Nothing to build: this repo uses pre-registered Entra clients, which is neither CIMD nor DCR, and the spec still allows that. The findings feed the video plan and step 12: guide 5 ("Other interactive MCP clients may not") says clients "normally" register through DCR, which is out of date. Reword it, and say whether Entra supports CIMD only once Microsoft's docs confirm it either way.

**Findings, 22 Dec (Microsoft Learn: `entra/agent-id/client-id-metadata-documents`, updated 8 Dec, and `entra/agent-id/secure-mcp-server-with-entra-id`, updated 17 Dec).** Liam: "we need to do this", so step 20 now includes building it, if the test below works; if not, guide 5 says how far we got.

- **Entra supports CIMD, in public preview** ("isn't recommended for production workloads"). Supported clients: Claude Code, Claude, Codex, and custom clients. Not VS Code or GitHub Copilot ("Microsoft first-party clients do not use CIMD"), nor ChatGPT. So VS Code keeps the pre-registered route; CIMD adds Claude Code.
- **The endpoint is live:** `https://login.microsoftonline.com/<tenant>/oauth21/2026-08`. Its `/.well-known/openid-configuration` has `"client_id_metadata_document_supported": true` (checked 22 Dec with `organizations`); `/.well-known/oauth-authorization-server` returns 404, but MCP clients try both. Its `issuer` is `…/oauth21/2026-08`, while Microsoft's page says tokens carry `…/v2.0`: check a real token.
- **Server changes (small):** protected resource metadata `authorization_servers` → the `oauth21/2026-08` endpoint; `scopes_supported` → `<App ID URI>/mcp.read`. Token validation as today: v2.0 tokens, audience the API's client ID, `scp` short name. Make it optional config, so the default (and VS Code) is unchanged: VS Code's Microsoft sign-in may not accept the new endpoint, unverified.
- **App registration:** App ID URI = the server's URL (`https://<app-host>/mcp`), as it must match the client's `resource`. Risk, from memory: Entra may accept `https://` App ID URIs only on a domain verified in the tenant, and `azurewebsites.net` isn't.
- **Admin:** add Claude Code's CIMD URL (`https://claude.ai/oauth/claude-code-client-metadata`) under Entra ID → Agents → Agent identities, then grant `mcp.read` for all users. Default user consent only allows `openid` and `User.Read`. No tenant allow-list of CIMD URLs.
- **Not on the pages:** which claim names a CIMD client in the token (`azp`), and the Graph call that grants a custom scope (`grant-agent-access-microsoft-365`, not read).
- **Test 1 (Liam, in his tenant, no Azure credit needed):** new app registration `CIMD test`, set App ID URI to `https://trading-cimd-test.azurewebsites.net/mcp`; if refused, try `https://<tenant>.onmicrosoft.com/mcp`. Accepted → build the optional setting, then a local sign-in test with Claude Code. Only the tenant domain → needs a custom domain; probably where the guide stops. Both refused → document that.
- Liam got CIMD working on AWS Cognito (insurance video 8, public Mon 28 Dec): if Entra works too, the re-record can show both clouds.

**Optional, may never be done:**

- Microsoft Foundry as a client: an agent that calls the MCP server with its own identity. Only if it runs on a free tier.

**Not built, on purpose:**

- Encryption at rest. The database is a read-only data mart of invented data.
- Local tokens that never expire. Entra ID is the answer in production.

**To check:**

- Nothing is shared across sessions.
- The token stored on the user's machine.
- How long the audit log and server logs are kept.
- MCP Inspector, GitHub Copilot and Claude Code all still connect now that the server refuses unknown `Origin` headers.
- **Tool descriptions (step 4).** The GitHub MCP server team said tool descriptions are where agents go wrong and where most of the effort should go. The skill for adding tools should make the description a required, reviewed part of every new tool, with a short checklist (what it returns, when not to use it, what each argument means).
- **VS Code re-approval.** VS Code asks for approval again when an MCP server's configuration changes, and organizations can restrict which servers developers may use. Worth one line in guide 2 (step 12) if it shows up during the recording.

