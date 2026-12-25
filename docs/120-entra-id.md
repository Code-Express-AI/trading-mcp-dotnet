# 5. Optional: Entra ID authentication for the MCP server

This guide follows on from [guide 4](110-azure-deployment.md): the server runs on Azure App Service and the data is in Azure SQL. Here we replace the shared token with sign-in through **Microsoft Entra ID**, and finish with VS Code signing you in with your Microsoft account and Copilot answering from the Azure database. The portal changes from time to time, so if a label has moved, look for the nearest match.

No Entra experience needed. A **tenant** is your organisation's directory of users and apps. Every Azure account comes with a tenant, so you already have one. You need to be an admin in the tenant. If you created your Azure account yourself, you are. With a work account, your company may not let you register apps or grant consent: use your own personal Azure account, or ask your Entra admin.

The server acts as an OAuth 2.0 **resource server**: it never issues tokens, it only checks tokens that Entra issues. You register the server with Entra as an API, say who may use it, then let a client get tokens for it. In our case, VS Code signs you in to Entra and gets a token, which the server checks on every request. The [optional test](#optional-test-from-the-command-line) near the end of this guide does the same from the command line, with the Azure CLI.

How a request works:

1. VS Code signs you in to Entra ID and gets a token for the server.
2. VS Code calls the server (`POST /mcp`) with the token in the `Authorization: Bearer` header.
3. The server checks the token's signature, issuer, audience, expiry, and scope or role, then runs the tool.
4. The tool connects to Azure SQL as `mcp_reader` and sets `caller_key` to the token's `oid`.

Entra signs you in to the **MCP server**, not to the database. The server still connects to Azure SQL as `mcp_reader`, with the same password as before. What changes is the caller: the server takes your object ID from the token's `oid` claim and sets it as `caller_key` in the session context of every connection, read-only. Row-level security filters on `caller_key` to decide which clients you see. Section 7 gives your object ID its clients.

This is the statement the server runs on each connection it opens (`McpServer/Repository/TradingRepository.cs`), with `@CallerKey` set to your object ID:

```sql
EXEC sys.sp_set_session_context @key = N'caller_key', @value = @CallerKey, @read_only = 1;
```

`@read_only = 1` means nothing that runs on the connection afterwards can change the value and switch to another caller.

The screens below are in the Azure portal. The Entra admin centre (entra.microsoft.com) has the same pages, if you prefer it.

**Contents**

- [1. Register the MCP server with Entra ID](#1-register-the-mcp-server-with-entra-id)
- [2. Expose the mcp.read scope](#2-expose-the-mcpread-scope)
- [3. Add an app role for service callers (optional)](#3-add-an-app-role-for-service-callers-optional)
- [4. Ask for version 2 tokens](#4-ask-for-version-2-tokens)
- [5. Decide who can sign in](#5-decide-who-can-sign-in)
- [6. Let VS Code sign in](#6-let-vs-code-sign-in)
- [7. Let your account see the clients](#7-let-your-account-see-the-clients)
- [8. Switch the web app to Entra](#8-switch-the-web-app-to-entra)
- [9. Connect VS Code](#9-connect-vs-code)
- [10. Check the audit log](#10-check-the-audit-log)
- [Optional: test from the command line](#optional-test-from-the-command-line)
- [Service clients (no signed-in user)](#service-clients-no-signed-in-user)
- [Testing Entra on your own machine](#testing-entra-on-your-own-machine)
- [What works today, and what doesn't](#what-works-today-and-what-doesnt)
- [Troubleshooting](#troubleshooting)
- [Production notes](#production-notes)
- [Clean up](#clean-up)
- [Give another person access](#give-another-person-access)
- [App registrations and enterprise applications](#app-registrations-and-enterprise-applications)
- [Why the web app isn't registered with Entra](#why-the-web-app-isnt-registered-with-entra)

## 1. Register the MCP server with Entra ID

This registers the server as an API. Entra never needs the web app's address ([why not?](#why-the-web-app-isnt-registered-with-entra)).

1. In the portal's top search bar, type `app regis` and click **App registrations**.

   ![Searching the portal for App registrations](images/azure/entra-01-search.png)

2. Click **+ New registration**, and fill in:
   - **Name**: `Trading MCP Server`.
   - **Supported account types**: **Single tenant only**.
   - **Redirect URI**: leave it empty.

   ![Register an application: Trading MCP Server, single tenant](images/azure/entra-02-register.png)

3. Click **Register**. The app's **Overview** opens. Copy two values and keep them with your other names:
   - **Application (client) ID**: we call it `<api-client-id>`. This is the app registration's own ID: tokens for the server are issued for it.
   - **Directory (tenant) ID**: we call it `<tenant-id>`. This is the ID of your whole tenant, not of this app: every app registration in it shows the same one. The server uses it in section 8 to accept only tokens issued by your tenant.

   ![The new app registration's overview, with the client and tenant IDs](images/azure/entra-03-overview.png)

## 2. Expose the mcp.read scope

A scope is a permission a signed-in user can give a client. The server only accepts user tokens that carry `mcp.read`.[^scope-check]

1. In the left menu, click **Manage** → **Expose an API**.
2. Next to **Application ID URI**, click **Add**, keep the suggested `api://<api-client-id>` and click **Save**.

   ![Expose an API, before adding a scope](images/azure/entra-04-expose-api.png)

3. Click **+ Add a scope**, and fill in:
   - **Scope name**: `mcp.read`.
   - **Who can consent?**: **Admins only**. Section 6 gives that consent for VS Code, so the people you assign in section 5 never see a prompt, and nobody else can consent.
   - **Admin consent display name**: `Read trading data`.
   - **Admin consent description**: `Read the synthetic trading data through the MCP server`.
   - **User consent display name** and **description**: the same again.
   - **State**: **Enabled**.

   ![Add a scope: mcp.read, Admins only](images/azure/entra-05-add-scope.png)

4. Click **Add scope**. It appears under **Scopes defined by this API**.

   ![The mcp.read scope, defined and enabled](images/azure/entra-06-scope-added.png)

## 3. Add an app role for service callers (optional)

Services that call the server without a signed-in user, such as a scheduled job or an AI agent with its own identity, can't use a scope. They get an app role instead. VS Code doesn't need this. If you won't have service callers, skip to section 4.

1. In the left menu, click **App roles**, then **+ Create app role**, and fill in:
   - **Display name**: `Mcp.Read.All`.
   - **Allowed member types**: **Applications**.
   - **Value**: `Mcp.Read.All`.
   - **Description**: `Read trading data (service callers with no user)`.
   - Tick **Do you want to enable this app role?**
2. Click **Apply**.

   ![App roles: Mcp.Read.All for applications](images/azure/entra-07-app-role.png)

Don't use `Mcp.Read` as the value. Entra compares role and scope values without regard to case, so it clashes with the `mcp.read` scope and the portal refuses it with "It contains duplicate value".

## 4. Ask for version 2 tokens

1. In the left menu, click **Manifest**, and stay on the **Microsoft Graph App Manifest** tab. The banner saying you'll no longer be able to view or save the manifest on this page is about the other tab, the Azure AD Graph manifest, so you can ignore it.
2. Find `"requestedAccessTokenVersion": null` in the `"api"` section (your browser's find, Ctrl+F or Cmd+F, helps). Change `null` to `2`.[^token-version]
3. Click **Save**. A message confirms the update.

   ![Manifest with requestedAccessTokenVersion set to 2](images/azure/entra-08-manifest.png)

Without this, Entra issues version 1 tokens, whose issuer and audience don't match what the server checks, and every call fails with 401.

If the portal no longer lets you edit the manifest, set `api.requestedAccessTokenVersion` to `2` another way, such as the Azure CLI (`az ad app update`) or Microsoft Graph.

## 5. Decide who can sign in

By default, anyone in your tenant, including guests, can get a token for the API. We turn that off and allow only the people we assign. This setting is under **Enterprise applications**, not **App registrations** ([why two places?](#app-registrations-and-enterprise-applications)).

1. Search the portal for `Enterprise applications` and open it. Click **Trading MCP Server**.

   ![Enterprise applications, with Trading MCP Server](images/azure/entra-09-enterprise-apps.png)

2. Click **Manage** → **Properties**. Set **Assignment required?** to **Yes**, leave **Visible to users?** at **No**, and click **Save**.

   ![Properties: Assignment required set to Yes](images/azure/entra-10-assignment-required.png)

3. Click **Users and groups**, then **+ Add user/group**.

   ![Users and groups: no assignments yet](images/azure/entra-11-users-and-groups.png)

4. Under **Users**, click **None Selected**. Tick your own account (the one you sign in to Azure with), then click **Select**.

   ![Selecting a user to assign](images/azure/entra-12-select-user.png)

5. Click **Assign**. Entra's free tier can't assign groups (that needs a paid Entra ID Premium P1 or Premium P2 licence), so assign people one by one. To add someone else later, see [Give another person access](#give-another-person-access).

   ![Add Assignment with one user selected](images/azure/entra-13-assign.png)

6. Your account is listed, with the role **Default Access**.

   ![Users and groups: one user assigned](images/azure/entra-14-assigned.png)

## 6. Let VS Code sign in

VS Code signs in to Entra with its own Microsoft client ID, `aebc6443-996d-45c2-90f0-388ff96faa56`[^clients] (Microsoft documents it in [Configure an MCP server on App Service for VS Code](https://learn.microsoft.com/azure/app-service/configure-authentication-mcp-server-vscode)). Adding it as an authorized client lets it ask for `mcp.read` without a consent prompt.

1. Open **App registrations** again. It opens on **Owned applications**, which may be empty even though you registered the app. Click **All applications**, then **Trading MCP Server**.

   ![App registrations, All applications tab](images/azure/entra-15-all-applications.png)

2. Click **Expose an API**, then **+ Add a client application**.
3. **Client ID**: `aebc6443-996d-45c2-90f0-388ff96faa56`. Under **Authorized scopes**, tick `api://<api-client-id>/mcp.read`. Click **Add application**.

   ![Add a client application: the VS Code client ID](images/azure/entra-16-add-vscode-client.png)

4. It appears under **Authorized client applications** with 1 scope. (Our screenshot also shows the Azure CLI, from the optional command-line test at the end of this guide.)

   ![Authorized client applications](images/azure/entra-17-authorized-clients.png)

## 7. Let your account see the clients

Row-level security decides which rows each caller can see. For an Entra caller it works like this:

1. When you sign in, Entra puts your object ID in the token, as the `oid` claim. The object ID is your account's permanent ID in the tenant.
2. On every database connection it opens, the server sets `caller_key` to that object ID, read-only, in the session context.
3. On every query, a security policy filters `Client`, `Account` and `Trade`. A row comes back only if `trading.CallerClient` has a row pairing that client with the current `caller_key`.

So `trading.CallerClient` is what links the person who signed in to the clients they can see. The data generator only adds rows for the static tokens. Your object ID has no rows yet, so the tools would find no clients and no accounts. There's no error, just empty results. Next we give your object ID every client.

1. Get your object ID:

   ```sh
   az ad signed-in-user show --query id -o tsv
   ```

2. Connect as the SQL admin and give that object ID every client. Set `SQLCMDPASSWORD` first if this terminal doesn't have it ([guide 4](110-azure-deployment.md#2-create-the-tables-and-load-the-data), section 2, step 1). Replace `<object-id>` and `<sql-server>`:

   ```sh
   sqlcmd -S tcp:<sql-server>.database.windows.net,1433 -d TradingDemo -U tradingadmin -Q "INSERT INTO trading.CallerClient (CallerKey, ClientId) SELECT N'<object-id>', ClientId FROM trading.Client; SELECT COUNT(*) AS rows_added FROM trading.CallerClient WHERE CallerKey = N'<object-id>';"
   ```

   The `INSERT … SELECT` adds one row for each client in `trading.Client`, pairing your object ID with that client's `ClientId`.

   You should see `200`. If you run it a second time, it fails with a primary key violation: the rows are already there, so you can ignore it. To see row-level security at work, give the object ID only some clients instead: change `SELECT N'<object-id>', ClientId` to `SELECT TOP 50 N'<object-id>', ClientId`.

Loading the data again with `--reset` deletes these rows, so run this again afterwards. The `local`, `copilot`, `claude` and `inspector` rows from the data generator are for static tokens and do nothing in Entra mode.

## 8. Switch the web app to Entra

Entra sign-in still ends in a bearer token, sent in the same `Authorization: Bearer` header as the static token from guide 4. What changes is where the token comes from. Instead of one shared string that you made, each person gets their own token from Entra when they sign in: signed, valid for about an hour, and carrying who they are. The server stops comparing a string and starts checking Entra's signature and the token's claims.[^bearer]

1. Set the web app to Entra mode, with your tenant ID and the API's client ID (the **Application (client) ID** on the app registration's **Overview**, from [section 1](#1-register-the-mcp-server-with-entra-id)):[^switch-back]

   ```sh
   az webapp config appsettings set --resource-group <resource-group> --name <web-app> --output none --settings "Auth__Mode=Entra" "Entra__TenantId=<tenant-id>" "Entra__ClientId=<api-client-id>"
   ```

2. Check the setting names:

   ```sh
   az webapp config appsettings list --resource-group <resource-group> --name <web-app> --query "[].name" -o tsv
   ```

   You should see `ConnectionStrings__Trading`, `AllowedHosts`, `Auth__Mode`, `Entra__TenantId` and `Entra__ClientId`. If `Mcp__Tokens__local` is still there, delete it as in [guide 4](110-azure-deployment.md#6-configure-the-web-app-and-test-it), step 7: Entra mode ignores it, and it's one less secret.

3. Check that the server now asks for a token. The app restarts after a settings change, so the first request can take a minute.

   Windows (PowerShell):

   ```powershell
   curl.exe -i -X POST https://<app-host>/mcp
   ```

   macOS / Linux:

   ```sh
   curl -i -X POST https://<app-host>/mcp
   ```

   You should get `HTTP/1.1 401 Unauthorized` and a header `WWW-Authenticate: Bearer resource_metadata="https://<app-host>/.well-known/oauth-protected-resource/mcp"`. That address tells clients where to sign in: open it in your browser and you'll see your tenant under `authorization_servers` and `api://<api-client-id>/mcp.read` under `scopes_supported`.

## 9. Connect VS Code

VS Code with GitHub Copilot reads MCP servers from `.copilot/mcp-config.json` in your home folder, a file it shares with the Copilot CLI.

1. In VS Code, open the Command Palette (**View** → **Command Palette**, or Ctrl+Shift+P, Cmd+Shift+P on macOS) and run **MCP: Open User Configuration**. Choose **Copilot Global (Recommended) mcp-config.json**, not **VS Code User Configuration (Legacy) mcp.json**. VS Code opens the file:
   - Windows: `%USERPROFILE%\.copilot\mcp-config.json`
   - macOS / Linux: `~/.copilot/mcp-config.json`

   ![Open User MCP Configuration: Copilot Global, Recommended, mcp-config.json](images/azure/vscode-00-open-user-config.png)

2. Add a `trading-azure` server, with your app's address. There's no token and no `headers`: VS Code signs you in instead. If the file already has other servers, add `trading-azure` alongside them inside `mcpServers`:

   ```json
   {
     "mcpServers": {
       "trading-azure": {
         "type": "http",
         "url": "https://<app-host>/mcp"
       }
     }
   }
   ```

   ![mcp-config.json with the trading-azure server](images/azure/vscode-01-mcp-config.png)

3. Save the file. Open the Command Palette (Ctrl+Shift+P, or Cmd+Shift+P on macOS), run **MCP: List Servers**, pick **trading-azure** and choose **Start Server**.
4. VS Code asks **Trust and run MCP server trading-azure?** Click **Trust**.

   ![Trust and run MCP server trading-azure?](images/azure/vscode-02-trust.png)

5. VS Code asks whether the server definition may sign in to Microsoft. Click **Allow**. (On macOS and Windows this is a small system dialog, shown here on macOS.)

   ![The MCP server definition wants to authenticate to Microsoft: Allow](images/azure/vscode-03-allow.png)

6. Pick your Microsoft account at the top of the window (or **Sign in to another account**, and sign in with the account you assigned in section 5).

   ![Choosing the account for trading-azure](images/azure/vscode-04-pick-account.png)

7. Open the **Output** panel (**View** → **Output**) and choose **MCP: trading-azure** in its list. After a few seconds it says **Discovered 8 tools**. The warnings above it, about failing to fetch authorization server metadata, are harmless as long as it then says **Discovered 8 tools**: VS Code tries two addresses before the one Entra uses.

   ![Output: Discovered 8 tools](images/azure/vscode-05-tools-discovered.png)

8. If the local `trading` server from guide 3 is running, stop it first (**MCP: List Servers** → **trading** → **Stop Server**): it has the same tools, and Copilot may use it instead. Open Copilot Chat in **Agent** mode and ask about the data. For example: "Using the trading-azure MCP server, find the accounts for Thompson." Copilot calls the tools and answers. The account numbers come back masked: Dynamic Data Masking hides them from `mcp_reader`.

   ![Copilot Chat lists four Thompson accounts, with masked account numbers](images/azure/vscode-06-copilot-answer.png)

## 10. Check the audit log

Every tool call is recorded with who made it. Connect as the SQL admin and look at the newest rows:

```sh
sqlcmd -S tcp:<sql-server>.database.windows.net,1433 -d TradingDemo -U tradingadmin -W -s "|" -Q "SELECT TOP 6 OccurredAtUtc, Source, ToolName, Caller, CallerKey, DatabaseUser, Success FROM trading.AuditLog ORDER BY AuditId DESC;"
```

The rows come in pairs, one written by the server and one by the stored procedure. `Caller` shows your account and object ID (`you@example.com [oid:…]`), `CallerKey` your object ID, and `DatabaseUser` is `mcp_reader`. A lone `procedure` row with no caller is the server's startup check, logged each time the app restarts.

## 11. Remove your own firewall rule

Guide 4 added a `ClientIp-…` firewall rule so your machine could run `sqlcmd`. While that rule exists, anything on your machine with the SQL admin password or your Entra sign-in can query the database directly, without going through the MCP server: a script, or an AI agent such as Claude Code running in your terminal. Only once the rule is gone does the firewall limit database access to the web app. We're done with `sqlcmd`, so let's delete it.

1. Find the rule's name:

   ```sh
   az sql server firewall-rule list --resource-group <resource-group> --server <sql-server> --query "[?starts_with(name, 'ClientIp')].name" -o tsv
   ```

2. Delete it, replacing `<rule-name>`. If there's more than one, for example after a new IP address, delete each:

   ```sh
   az sql server firewall-rule delete --resource-group <resource-group> --server <sql-server> --name <rule-name>
   ```

3. Check that the database now refuses your machine: run the `sqlcmd` command from section 10 again. It should fail with error 40615, "Client with IP address … is not allowed". A firewall change can take up to five minutes to apply, so if it still connects, wait and try again.
4. Check that the app still works: ask Copilot the question from section 9 again. The web app connects from its own addresses (guide 4, section 4), so it still gets in.

To run `sqlcmd` again later, for example to give another person access, add a rule for that session only and delete it afterwards. Open the SQL server, then **Security** → **Networking**, click **+ Add your client IPv4 address**, then **Save**. When you're done, delete it as in step 2. In production, admin access works the same way, with approval and a time limit: see "Give admins just-in-time access" in [Before you go to production](before-production.md#govern).

## Optional: test from the command line

To call the server with a token from the command line, for example with MCP Inspector, add the Azure CLI as a client too. Remove it again afterwards: while it's listed, every assigned user can get a token from the command line without a consent prompt.

1. Check that `04b07795-8ddb-461a-bbee-02f9e1bf7b46` is Microsoft's Azure CLI (the ID is the same in every tenant):

   ```sh
   az ad sp show --id 04b07795-8ddb-461a-bbee-02f9e1bf7b46 --query displayName -o tsv
   ```

   It should print `Microsoft Azure CLI`. If it says the resource doesn't exist, your tenant has no record of the Azure CLI yet, and that's fine: go on to step 2.
2. Add it as in section 6: **Expose an API** → **+ Add a client application**, client ID `04b07795-8ddb-461a-bbee-02f9e1bf7b46`, tick the scope, **Add application**.
3. Get a token and call a tool. The token lasts about an hour, and it's a password while it lasts, so don't print it:

   Windows (PowerShell):

   ```powershell
   $env:ENTRA_TOKEN = az account get-access-token --scope api://<api-client-id>/mcp.read --query accessToken -o tsv
   npx @modelcontextprotocol/inspector --cli https://<app-host>/mcp --header "Authorization: Bearer $env:ENTRA_TOKEN" --method tools/call --tool-name get_dataset_info
   ```

   macOS / Linux:

   ```sh
   export ENTRA_TOKEN=$(az account get-access-token --scope api://<api-client-id>/mcp.read --query accessToken -o tsv)
   npx @modelcontextprotocol/inspector --cli https://<app-host>/mcp --header "Authorization: Bearer $ENTRA_TOKEN" --method tools/call --tool-name get_dataset_info
   ```

   If getting the token asks for interaction or consent, run `az login --tenant <tenant-id> --scope api://<api-client-id>/mcp.read` and try again.
4. When you're done, remove the Azure CLI: **Expose an API** → **Authorized client applications** → click `04b07795-…` → **Delete**. Keep the VS Code entry.

## Service clients (no signed-in user)

A service, such as a scheduled job, gets a token with the client credentials flow and the `Mcp.Read.All` app role from section 3. If you skipped section 3, do it first.

1. Register a second app, for example `Trading MCP Client (daemon)`.
2. Under **Certificates & secrets**, add a client secret (use a certificate in production).
3. Under **API permissions** → **Add a permission** → **My APIs** → **Trading MCP Server** → **Application permissions**, tick `Mcp.Read.All`, then click **Grant admin consent**.
4. Get a token. Windows (PowerShell):

   ```powershell
   $body = @{
     grant_type = "client_credentials"
     client_id = "<daemon-client-id>"
     client_secret = "<daemon-secret>"
     scope = "api://<api-client-id>/.default"
   }
   (Invoke-RestMethod -Method Post -Uri "https://login.microsoftonline.com/<tenant-id>/oauth2/v2.0/token" -Body $body).access_token
   ```

   macOS / Linux:

   ```bash
   curl -s -X POST "https://login.microsoftonline.com/<tenant-id>/oauth2/v2.0/token" \
     -d "grant_type=client_credentials" \
     -d "client_id=<daemon-client-id>" \
     -d "client_secret=<daemon-secret>" \
     -d "scope=api://<api-client-id>/.default"
   ```

5. Give the service's object ID its clients, as in section 7. Get the object ID with `az ad sp show --id <daemon-client-id> --query id -o tsv`.

Avoid pasting live tokens into third-party websites. A valid token has `aud` set to your API's client ID, `iss` ending in `/v2.0`, and either `scp` containing `mcp.read` (user tokens) or `roles` containing `Mcp.Read.All` (service tokens).

## Testing Entra on your own machine

The server can check Entra tokens locally too. From the repository root:

```sh
dotnet user-secrets set "Auth:Mode" "Entra" --project McpServer
dotnet user-secrets set "Entra:TenantId" "<tenant-id>" --project McpServer
dotnet user-secrets set "Entra:ClientId" "<api-client-id>" --project McpServer
dotnet run --project McpServer
```

Setting `Auth:Mode` back to `StaticTokens` returns to the bearer-token mode of the earlier guides.

## What works today, and what doesn't

**Works:** VS Code with GitHub Copilot, signing in as in section 9, and anything that can send an `Authorization: Bearer` header: service callers, scripts, your own agents, and clients that let you supply a token or custom headers.

**Other interactive MCP clients may not.** The MCP authorization flow expects a client to register itself with the authorization server, normally through Dynamic Client Registration (DCR). **Entra ID doesn't offer DCR**, so clients that insist on it can't complete the flow. VS Code avoids this with its own pre-registered client ID, which is why section 6 adds it. In practice:

- Clients that let you enter a pre-registered client ID can work, if you register them as a public client in Entra with the right redirect URIs, and add them as in section 6.
- Some clients send an RFC 8707 `resource` parameter, which the Entra v2.0 endpoint has been reported to reject (`AADSTS901002`).
- I found at least one report of Claude's custom connectors failing against Entra for these reasons. **Test each client you plan to use before relying on it.**
- A common workaround is an authorization gateway in front of the server that handles client registration and token exchange.

## Troubleshooting

| Symptom | Likely cause |
|---------|--------------|
| 401, log says issuer invalid | Token is version 1 (`iss` is `sts.windows.net`). Set `requestedAccessTokenVersion` to 2 (section 4) and sign in again. |
| 401, log says audience invalid | The token was requested for a different resource. The scope must be `api://<api-client-id>/...`. |
| 401, signature or key errors | Wrong `Entra__TenantId`, or the server can't reach `login.microsoftonline.com`. |
| Sign-in fails with `AADSTS50105` | Your account isn't assigned to Trading MCP Server (section 5). |
| VS Code asks for consent, or sign-in fails with a consent error (`AADSTS65001`) | VS Code's client ID isn't under **Authorized client applications** (section 6). |
| VS Code shows no tools from trading-azure | Look at **Output** → **MCP: trading-azure**. Check the URL ends in `/mcp`, then restart the server from **MCP: List Servers**. |
| VS Code never asks you to sign in, and **Output** says the server "requires authentication" or the connection timed out | trading-azure isn't allowed to use your Microsoft account. See [VS Code doesn't offer to sign in](#vs-code-doesnt-offer-to-sign-in). |
| Tools work, but find no accounts, or report "Unknown accountKey" | Your object ID has no rows in `trading.CallerClient` (section 7). |
| 403 with a valid token | The token has neither `scp` = `mcp.read` nor `roles` = `Mcp.Read.All`. For service clients, check admin consent was granted. |
| The portal refuses the app role with "It contains duplicate value" | The role value clashes with the scope, ignoring case. Use `Mcp.Read.All` (section 3). |
| Works with a token from the command line, but not in a client | The client can't complete OAuth discovery or registration. See "What works today". |

### VS Code doesn't offer to sign in

VS Code remembers which MCP servers may use your Microsoft account. If the **Allow** dialog from section 9 was closed, or you've connected to the server before, VS Code may not ask again, and **MCP: List Servers** offers only **Start**, **Stop** and **Disable**.

1. Click the **Accounts** icon (bottom left), then your Microsoft account, then **Manage Trusted MCP Servers**.

   ![Accounts menu: Manage Trusted MCP Servers](images/azure/vscode-07-trusted-servers-menu.png)

2. Tick **trading-azure** and click **OK**. If it's listed more than once, tick each one.

   ![Manage Trusted MCP Servers with trading-azure ticked](images/azure/vscode-08-trusted-servers.png)

3. Run **MCP: List Servers**, pick **trading-azure** and choose **Restart Server**. **Output** → **MCP: trading-azure** should say **Discovered 8 tools**.

## Production notes

- Use certificates, not client secrets, for service clients, or better, managed identities when the caller runs in Azure.
- Entra gives you Conditional Access, MFA, token lifetime policy, sign-in logs and instant revocation. Pair the server's audit table with Entra's sign-in logs for end-to-end traceability.
- Keep scopes narrow. If you later add write tools, give them a separate scope (for example `mcp.write`) and a separate policy, so read-only callers can never reach them.
- Keep **Assignment required** on (section 5), and review the assigned users regularly.
- For the rest, see [Before you go to production](before-production.md).

## Clean up

1. In VS Code, delete the `trading-azure` entry from `mcp-config.json`. To sign VS Code out, click the **Accounts** icon (bottom left), choose your account and **Sign out**.
2. Delete the app registration: **App registrations** → **All applications** → **Trading MCP Server** → **Delete**. If it still appears under **Enterprise applications**, delete it there too.
3. The `CallerClient` rows go when you delete the database, as in [guide 4](110-azure-deployment.md#clean-up).

## Give another person access

Each person needs three things: an account in your tenant, an assignment to the app, and their own rows in `trading.CallerClient`. Without the rows they can sign in, but they see no clients. Say a new colleague, `newuser@mycompany.com`, needs access. If they aren't under **Users** in the portal, create them with **+ New user** → **Create new user**, with a sign-in name on a domain your tenant owns (`mycompany.com` if you've added it, otherwise `<tenant>.onmicrosoft.com`). Someone from another organisation is invited as a guest instead, which this guide doesn't cover. Then assign them as in section 5: **Enterprise applications** → **Trading MCP Server** → **Users and groups** → **+ Add user/group**, one person at a time on the free tier. Get their object ID, and give it their clients as in section 7. If you removed your firewall rule (section 11), add it back for this and delete it again afterwards. This example gives them only the Thompsons, so you can see row-level security at work:

```sh
az ad user show --id newuser@mycompany.com --query id -o tsv
sqlcmd -S tcp:<sql-server>.database.windows.net,1433 -d TradingDemo -U tradingadmin -Q "INSERT INTO trading.CallerClient (CallerKey, ClientId) SELECT N'<object-id>', ClientId FROM trading.Client WHERE FullName LIKE N'% Thompson'; SELECT COUNT(*) AS rows_added FROM trading.CallerClient WHERE CallerKey = N'<object-id>';"
```

They then connect VS Code as in section 9 and sign in as `newuser@mycompany.com`, with no consent prompt, because you consented for everyone you assign. Copilot finds the Thompson accounts for them, and no other clients. To take access away, remove their assignment under **Users and groups**, which stops them signing in, then delete their rows with `DELETE FROM trading.CallerClient WHERE CallerKey = N'<object-id>';`.

## App registrations and enterprise applications

The portal shows Trading MCP Server in two places, and they're two halves of one app:

| | App registration | Enterprise application |
|---|---|---|
| What it is | The app's **definition**, the blueprint | The app's **presence in a tenant**, the installed copy |
| Entra's name for it | Application object | Service principal |
| Holds | Client ID, scopes (`mcp.read`), app roles, manifest (`requestedAccessTokenVersion`), secrets, authorized client applications | Who may use it (**Assignment required?**, users and groups), consents granted, sign-in logs |
| How many | One, in the tenant that owns the app | One in every tenant that uses the app |
| In this guide | Sections 1 to 4, and 6 | Section 5 |

If you think in code, the app registration is the class and the enterprise application is the instance in your tenant.

When we registered the app in section 1, Entra created both. Microsoft's own apps are different: VS Code and the Azure CLI are registered in Microsoft's tenant, and yours holds only their enterprise applications. That's why the command-line test looks up the Azure CLI with `az ad sp show` (`sp` for service principal), and why you won't find it under App registrations.

In short: the app registration says what the app is, and the enterprise application says who in this tenant can use it.

## Why the web app isn't registered with Entra

Section 1 registers the server as an API, not the web app. The registration holds no address, and Entra never learns that the web app exists. The link runs the other way: in section 8, `Entra__TenantId` and `Entra__ClientId` tell the server to accept only tokens that this tenant issued for this API. The server checks each token itself, in [`EntraAuthExtensions.cs`](../McpServer/Auth/EntraAuthExtensions.cs), so the same registration works wherever the server runs, including on your own machine (see [Testing Entra on your own machine](#testing-entra-on-your-own-machine)).

Clients find Entra through the server. A request without a token gets a 401 that points to `/.well-known/oauth-protected-resource/mcp`, which names your tenant and the `mcp.read` scope.

App Service also has a built-in **Authentication** setting, often called Easy Auth, which registers the web app with Entra and checks sign-ins before requests reach your code. We leave it off, so the checks stay in C# where you can read and test them, and the same code runs locally and on Azure.

[^clients]: **Well-known client IDs.** Microsoft's own tools sign in to Entra with fixed client IDs, the same in every tenant. These are the ones you're most likely to add under **Authorized client applications**:

    | Client | Client ID |
    |---|---|
    | VS Code (including GitHub Copilot) | `aebc6443-996d-45c2-90f0-388ff96faa56` |
    | Azure CLI (`az`) | `04b07795-8ddb-461a-bbee-02f9e1bf7b46` |
    | Azure PowerShell (`Connect-AzAccount`) | `1950a258-227b-4e31-a9cf-717495945fc2` |

    Add only the clients you use. Each one you add can get a token for the server for any assigned user, without a consent prompt. Before adding an ID, check which app it is with `az ad sp show --id <client-id> --query displayName -o tsv`.

[^switch-back]: **Switching back to the static token.** Set `Auth__Mode=StaticTokens` and add a `local` token again (make one as in [guide 4](110-azure-deployment.md#6-configure-the-web-app-and-test-it), step 2), in one command: `az webapp config appsettings set --resource-group <resource-group> --name <web-app> --output none --settings "Auth__Mode=StaticTokens" "Mcp__Tokens__local=<token>"`. The server won't start in static mode without a token, and its log says so. The Entra settings can stay: static mode ignores them, so switching back to Entra later only needs `Auth__Mode=Entra`. Then delete the token again, as in guide 4, section 6, step 7.

[^scope-check]: **Where the server checks the scope.** In [`EntraAuthExtensions.cs`](../McpServer/Auth/EntraAuthExtensions.cs), in two stages. First the JWT bearer handler checks the token's signature, issuer, audience and expiry. A token that fails any of them gets 401. Then the `McpRead` authorization policy calls `HasScopeOrRole`. It splits the `scp` claim on spaces, because Entra puts all of a user's scopes in one string, and looks for `mcp.read`. For service clients it looks for `Mcp.Read.All` in the `roles` claim instead. Both comparisons ignore case. A valid token with neither gets 403. `McpServerApplication.cs` applies the policy to the `/mcp` endpoint with `RequireAuthorization`. The names come from the `Entra:RequiredScope` and `Entra:RequiredRole` settings, which default to `mcp.read` and `Mcp.Read.All`.

[^token-version]: **Version 1 and version 2 tokens.** Entra issues two token formats. The version doesn't depend on how the client signs in, but on this setting in the API's manifest: with `null`, Entra issues version 1 tokens. The two are equally secure: both are signed the same way, and the server checks them the same way. They differ in format. A version 2 token has the issuer `https://login.microsoftonline.com/<tenant-id>/v2.0`, the API's client ID as its audience, and fewer claims, so less personal information travels with each request. Microsoft recommends version 2 for new apps. The server expects the version 2 issuer, so a version 1 token gets 401 with "issuer invalid" in the log (see [Troubleshooting](#troubleshooting)).

[^bearer]: **Static tokens and Entra tokens.** Both travel in the same `Authorization: Bearer` header. Only the token changes:

    | | Static token (guide 4) | Entra token (this guide) |
    |---|---|---|
    | Who makes it | You, once | Entra, every time someone signs in |
    | What it is | A random string | A signed JWT that says who you are (`oid`), which API it's for (`aud`) and what you may do (`scp`) |
    | Shared? | Yes, everyone uses the same one | No, one per person |
    | Lifetime | Until you delete it | About an hour, then the client gets a new one |
    | How the server checks it | Compares the string | Checks Entra's signature, then the claims |
