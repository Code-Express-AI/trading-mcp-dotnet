# 4. Optional: deploy to Azure

This guide puts the trading demo on Azure: the database on **Azure SQL Database**, the MCP server on **Azure App Service**, and sign-in with **Microsoft Entra ID** instead of a shared token. At the end, VS Code signs you in with your Microsoft account and Copilot answers questions from the cloud copy.

This guide assumes you know .NET but have never used Azure. You don't need much SQL: every command is given in full. We go click by click, with a screenshot for each step, because the Azure portal has a lot of options and most of them don't matter here. When a screen has settings we don't mention, leave them as they are.

Everything fits Azure's free tiers: the [Azure SQL Database free offer](https://learn.microsoft.com/azure/azure-sql/database/free-offer) and the App Service **Free (F1)** plan. The portal changes from time to time, so if a label has moved, look for the nearest match.

> **New Azure account?** A brand-new free account can't create the web app in section 3: its App Service quota is zero. [Azure troubleshooting](azure-troubleshooting.md) explains the fix: you'll need to upgrade to pay-as-you-go, but don't worry, everything we select stays within the free tiers. Read it before you start, and save yourself some time figuring out why you can't create a new App Service.

**Contents**

- [Before you start](#before-you-start)
- [1. Create the database](#1-create-the-database)
- [2. Create the tables and load the data](#2-create-the-tables-and-load-the-data)
- [3. Create the web app](#3-create-the-web-app)
- [4. Let the web app reach the database](#4-let-the-web-app-reach-the-database)
- [5. Publish and deploy the server](#5-publish-and-deploy-the-server)
- [6. Configure the web app and test it](#6-configure-the-web-app-and-test-it)
- [7. Switch to Entra ID sign-in](#7-switch-to-entra-id-sign-in)
- [The first call after a quiet spell](#the-first-call-after-a-quiet-spell)
- [Optional: auditing and ledger digests](#optional-auditing-and-ledger-digests)
- [Clean up](#clean-up)
- [Before you go to production](#before-you-go-to-production)

## Before you start

You need:

- An Azure account where you're the owner of the subscription.
- The .NET 10 SDK and this repository, as in the earlier guides.
- **sqlcmd**, to run the SQL scripts. Install it with one of these, then open a new terminal and check that `sqlcmd --version` works:

  Windows (PowerShell):

  ```powershell
  winget install sqlcmd
  ```

  macOS / Linux:

  ```sh
  brew install sqlcmd
  ```

  On Linux without Homebrew, see [Download and install sqlcmd](https://learn.microsoft.com/sql/tools/sqlcmd/sqlcmd-download-install).
- The **Azure CLI**, to create database firewall rules and deploy the server. Install it with one of these:

  Windows (PowerShell):

  ```powershell
  winget install --exact --id Microsoft.AzureCLI
  ```

  macOS:

  ```sh
  brew install azure-cli
  ```

  On Linux, see [Install the Azure CLI on Linux](https://learn.microsoft.com/cli/azure/install-azure-cli-linux).
- Optional: Node.js, only for the MCP Inspector test in section 6.

Open a new terminal, so it finds both tools, and run every command from the repository root. Sign in to Azure. On Windows this opens a Windows sign-in dialog; on macOS and Linux it opens your browser. If it asks which subscription to use, pick yours:

```sh
az login
```

### Names

Pick your names before you start and write them down. The screenshots show the names we used, which end in the region:

| What | Name in this guide | Notes |
|---|---|---|
| Resource group | `rg-trading-demo` | A folder for everything below. Deleting it deletes the lot |
| SQL server | `sql-trading-demo-<your initials>` | Must be unique across all of Azure |
| Database | `TradingDemo` | |
| SQL admin login | `tradingadmin` | |
| MCP server's login | `mcp_reader` | Don't change this name: the SQL scripts create it and the server's connection string uses it. You make its password in section 2 |
| App Service plan | `asp-trading-demo` | |
| Web app | `app-trading-demo` | |

Wherever a command shows `<resource-group>`, `<sql-server>` or `<web-app>`, put in your own name, without the angle brackets.

## 1. Create the database

1. Sign in to the [Azure portal](https://portal.azure.com). If a "Welcome to Azure" box appears, close it.
2. Under **Create a resource**, click **SQL databases** (or **SQL Database**).

   ![Azure portal home page, with SQL databases under Create a resource](images/azure/sql-01-portal-home.png)

3. The **Create SQL Database** page opens on the **Basics** tab. Check that the banner says **Free offer applied!** If it doesn't, click **Apply offer**. Without it you pay for the database.

   ![Create SQL Database, Basics tab, with the free offer banner](images/azure/sql-02-create-database.png)

4. **Subscription**: leave it as it is.
5. **Resource group**: click **Create new**, enter `rg-trading-demo` and click **OK**.
6. **Database name**: enter `TradingDemo`.
7. **Server**: click **Create new**. On the **Create SQL Database Server** page:
   - **Server name**: your SQL server name, for example `sql-trading-demo-jb`.
   - **Location**: a region near you.
   - **Authentication method**: **Use both SQL and Microsoft Entra authentication**. The MCP server logs in with a SQL password, so Entra-only authentication would lock it out.
   - **Set Microsoft Entra admin**: click **Set admin** and pick your own account.
   - **Server admin login**: `tradingadmin`.
   - **Password** and **Confirm password**: a strong password. Save it in your password manager: you need it in section 2.
   - Click **OK**.

   ![Create SQL Database Server, with both authentication methods selected](images/azure/sql-03-create-server.png)

8. Back on **Basics**, check **Compute + storage** says **General Purpose - Serverless**. Under **Behavior when free offer limit reached**, leave **Auto-pause the database until next month** selected, so you're never charged.

   ![Basics tab filled in](images/azure/sql-04-basics.png)

9. Click **Next : Networking**.
   - **Connectivity method**: **Public endpoint**.
   - **Allow Azure services and resources to access this server**: **No**. **Yes** would let in every Azure customer's resources, not just your app.
   - **Add current client IP address**: **Yes**, so your own machine can run the scripts. Your IP address can change over time. If `sqlcmd` later fails with error 40615, add your new IP address as in [Azure troubleshooting](azure-troubleshooting.md#sqlcmd-fails-with-error-40615-client-with-ip-address--is-not-allowed).
   - **Connection policy**: **Default**.

   ![Networking tab: public endpoint, Azure services No, current client IP Yes](images/azure/sql-05-networking.png)

10. Scroll down. **Minimum TLS version**: **TLS 1.2**.[^tls]

    ![Networking tab: minimum TLS version 1.2](images/azure/sql-06-networking-tls.png)

11. Click **Next : Security**. **Enable Microsoft Defender for SQL**: **Not now**. Leave **Ledger** as **Not configured**: it would make every table a ledger table, and the project's scripts already create the one ledger table they need, the audit log. To store the digests of the `TradingDemo` database's audit log ledger table in immutable storage (Azure Blob Storage), see [Optional: auditing and ledger digests](#optional-auditing-and-ledger-digests).

    ![Security tab: Defender Not now, Ledger not configured](images/azure/sql-07-security.png)

12. Click **Next : Additional settings**. **Use existing data**: **None**. Leave the collation as it is.

    ![Additional settings tab: no existing data, default collation](images/azure/sql-08-additional-settings.png)

13. Click **Review + create**. Check the summary: your resource group, region, database name and server, **SQL and Microsoft Entra authentication**, and an estimated cost of 0.

    ![Review + create, top of the summary](images/azure/sql-09-review.png)

    Further down, **Allow Azure services** should be **No** and **Minimum TLS version** **1.2**.

    ![Review + create, networking and security summary](images/azure/sql-10-review-more.png)

14. Click **Create**. It takes a few minutes. When the page says **Your deployment is complete**, the database is ready.

    ![Your deployment is complete](images/azure/sql-11-deployed.png)

## 2. Create the tables and load the data

Now we run the same SQL scripts as the Docker setup, from your own machine. The database already exists, so we skip `00_create_database.sql`.

1. Put the admin password in an environment variable, so it never appears in a command or your shell history. sqlcmd reads it from `SQLCMDPASSWORD`. When you run the command, it waits for the SQL admin password. Paste it and press Enter. On Windows you see an asterisk for each character. On macOS and Linux nothing shows as you paste or type, and there's no prompt either: the cursor just waits.

   Windows (PowerShell):

   ```powershell
   $secure = Read-Host 'SQL admin password' -AsSecureString
   $env:SQLCMDPASSWORD = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure))
   ```

   macOS / Linux:

   ```sh
   read -s SQLCMDPASSWORD && export SQLCMDPASSWORD
   ```

   The variable lasts until you close the terminal, so use the same window for the rest of this guide if you can.

2. Check the connection. Replace `<sql-server>` with your server name:

   ```sh
   sqlcmd -S tcp:<sql-server>.database.windows.net,1433 -d TradingDemo -U tradingadmin -Q "SELECT DB_NAME() AS db"
   ```

   You should see `TradingDemo`. If you get error **40613** ("not currently available"), the database is waking up: wait a minute and try again. Error **18456** means a wrong password: run step 1 again.

3. Make a password for `mcp_reader`, the locked-down database user the MCP server logs in as. This creates a random one in `MCP_READER_PASSWORD` and shows it once. Save it in your password manager.

   Windows (PowerShell):

   ```powershell
   $env:MCP_READER_PASSWORD = 'Tr-' + [guid]::NewGuid().ToString('N')
   $env:MCP_READER_PASSWORD
   ```

   macOS / Linux:

   ```sh
   export MCP_READER_PASSWORD="Tr-$(openssl rand -hex 16)"
   echo "$MCP_READER_PASSWORD"
   ```

   The `Tr-` prefix meets Azure SQL's password rules (upper case, lower case, digits and a symbol), and the password has no characters that a command line can mangle.

4. Run the three scripts. `02_security.sql` reads `MCP_READER_PASSWORD` and stops if it isn't set. Keep the quotes round the file list: PowerShell splits it at the commas otherwise.

   ```sh
   sqlcmd -S tcp:<sql-server>.database.windows.net,1433 -d TradingDemo -U tradingadmin -b -i "sql/01_schema.sql,sql/02_security.sql,sql/03_procedures.sql"
   ```

   If it stops with "MCP_READER_PASSWORD is not set", `01_schema.sql` has already run. Set the variable (step 3), then run only the other two: `-i "sql/02_security.sql,sql/03_procedures.sql"`.

5. Check that the stored procedures are there:

   ```sh
   sqlcmd -S tcp:<sql-server>.database.windows.net,1433 -d TradingDemo -U tradingadmin -Q "SELECT COUNT(*) AS procedures FROM sys.procedures"
   ```

   You should see `10`.

6. Load the data. The data generator reads its connection string from `TRADING_DB_CONNECTION`, which we build from the password already in `SQLCMDPASSWORD`:

   Windows (PowerShell):

   ```powershell
   $env:TRADING_DB_CONNECTION = "Server=tcp:<sql-server>.database.windows.net,1433;Database=TradingDemo;User ID=tradingadmin;Password=$env:SQLCMDPASSWORD;Encrypt=True;Connect Timeout=60"
   dotnet run --project DataGenerator -- --reset
   ```

   macOS / Linux:

   ```sh
   export TRADING_DB_CONNECTION="Server=tcp:<sql-server>.database.windows.net,1433;Database=TradingDemo;User ID=tradingadmin;Password=$SQLCMDPASSWORD;Encrypt=True;Connect Timeout=60"
   dotnet run --project DataGenerator -- --reset
   ```

   It takes a minute or two over the internet, and ends by printing the row counts.

Never add `TrustServerCertificate=True` to an Azure SQL connection string. Azure has a proper certificate, so leave certificate checking on.

## 3. Create the web app

The web app is where the MCP server runs.

1. Go back to the portal home page (click **Microsoft Azure** at the top left). Under **Create a resource**, click **Web App**.

   ![Portal home page, with Web App under Create a resource](images/azure/app-01-portal-home.png)

2. On the **Basics** tab:
   - **Resource group**: pick `rg-trading-demo` from the list. Don't click **Create new**.
   - **Name**: `app-trading-demo`. With **Secure unique default hostname** on (the default), Azure adds a random suffix to the address, so the name needn't be unique.
   - **Publish**: **Code**.
   - **Runtime stack**: **.NET 10 (LTS)**.
   - **Operating System**: **Linux**.
   - **Region**: the same region as the database if you can. On a new account, that region may have no quota: see [Azure troubleshooting](azure-troubleshooting.md#creating-the-web-app-fails-with-operation-cannot-be-completed-without-additional-quota). The web app and the database can be in different regions; ours ended up in Sweden Central with the database in France Central.
3. **Linux Plan**: click **Create new**, enter `asp-trading-demo` and click **OK**.

   ![New App Service Plan name box](images/azure/app-02-new-plan.png)

4. **Pricing plan**: this defaults to a paid plan. Open the list and choose **Free F1 (1 GB memory)**. If Free F1 isn't in the list, click **Explore pricing plans** and pick it there. If you change the region or the plan afterwards, the portal switches this back to a paid plan, so choose Free F1 again.

   ![Pricing plan set to Free F1](images/azure/app-03-pricing-f1.png)

5. **Zone redundancy**: leave it **Disabled**. The Basics tab now looks like this:

   ![Basics tab filled in, with the Free F1 plan](images/azure/app-04-basics.png)

6. Click **Next : Database**. Leave it as it is: we already have a database.
7. Click **Next : Deployment**. **Continuous deployment**: **Disable**. Turning it on writes a GitHub Actions workflow into your fork and deploys on every push. For a demo, one deploy from the command line (section 5) is simpler. For production, see [Before you go to production](#before-you-go-to-production).

   ![Deployment tab: continuous deployment disabled](images/azure/app-05-deployment.png)

8. Click **Next : Networking**. **Enable public access**: **On**. Virtual network integration isn't available on the free plan.

   ![Networking tab: public access on](images/azure/app-06-networking.png)

9. Click **Next : Monitor + secure**. **Enable Application Insights**: **No**, and leave **Enable Defender for App Service** unticked. Both cost money beyond the free tier.

   ![Monitor + secure tab: Application Insights No, Defender unticked](images/azure/app-07-monitor.png)

10. Click **Review + create**. Check that it says **Free sku**, **Estimated price - Free**, and that the region is the one you picked. If it shows a price, go back to **Basics** and choose Free F1 again. (Our first try, shown here, was in France Central. A new account's quota stopped it there.)

    ![Review + create: Free sku](images/azure/app-08-review.png)

11. Click **Create**. If it fails with a quota or region error, see [Azure troubleshooting](azure-troubleshooting.md). Otherwise you see **Deployment is in progress**, then **Your deployment is complete**.

    ![Deployment in progress](images/azure/app-09-deploying.png)

12. Click **Go to resource**. On the web app's **Overview**, find **Default domain**, something like `app-trading-demo-a1b2c3d4e5f6g7h8.swedencentral-01.azurewebsites.net`. Copy it and keep it: it's your server's address. We call it `<app-host>` from here on.

    ![Web app overview, with the Default domain](images/azure/app-10-overview.png)

## 4. Let the web app reach the database

The database firewall only lets in addresses you list. So far that's your own machine. Now we add the addresses the web app connects from.

1. On the web app, type `networking` in the search box at the top of the left menu, and click **Networking**. Under **Outbound traffic configuration**, **Outbound IPv4 addresses** lists them: often 20 or 30 addresses, separated by commas.

   ![Web app networking, with the outbound IPv4 addresses](images/azure/fw-01-app-outbound-ips.png)

2. Add one firewall rule per address. Typing 30 rules into the portal is slow, so we let the Azure CLI do it:

   Windows (PowerShell):

   ```powershell
   $ips = (az webapp show --resource-group <resource-group> --name <web-app> --query possibleOutboundIpAddresses -o tsv).Split(',')
   foreach ($ip in $ips) { az sql server firewall-rule create --resource-group <resource-group> --server <sql-server> --name ("app-" + $ip.Replace('.', '-')) --start-ip-address $ip --end-ip-address $ip --output none }
   ```

   macOS / Linux:

   ```sh
   for ip in $(az webapp show --resource-group <resource-group> --name <web-app> --query possibleOutboundIpAddresses -o tsv | tr ',' ' '); do
     az sql server firewall-rule create --resource-group <resource-group> --server <sql-server> --name "app-${ip//./-}" --start-ip-address "$ip" --end-ip-address "$ip" --output none
   done
   ```

   `possibleOutboundIpAddresses` includes every address the app might use, not just today's. It takes a minute or two.

3. Check the rules in the portal: open your SQL server (search for its name in the top search bar), then **Security** → **Networking**. Under **Firewall rules** you should see one `app-…` rule per address, plus a `ClientIp-…` rule for your own machine. You delete that one at the end of the Entra guide, once you no longer need `sqlcmd`.

   ![SQL server networking, with one app- firewall rule per address](images/azure/fw-02-sql-firewall-rules.png)

   Scroll down to **Exceptions**: **Allow Azure services and resources to access this server** stays unticked.

   ![Exceptions: Allow Azure services and resources unticked](images/azure/fw-03-allow-azure-services-off.png)

   If you add rules by hand in the portal instead, click **Save** at the bottom, then reload the page and check they're still there. A rule can fail to save: see [Azure troubleshooting](azure-troubleshooting.md#a-firewall-rule-doesnt-save).

## 5. Publish and deploy the server

1. Build the server for release:

   ```sh
   dotnet publish McpServer/McpServer.csproj --configuration Release --output ./publish
   ```

2. Zip the output. The zip must contain the files themselves, not a `publish` folder.

   Windows (PowerShell):

   ```powershell
   tar -a -c -f publish.zip -C publish .
   ```

   Don't use `Compress-Archive` in Windows PowerShell 5.1: it writes backslashes in the zip's paths, which App Service on Linux can't unpack, so the deploy fails.

   macOS / Linux:

   ```sh
   (cd publish && zip -r ../publish.zip .)
   ```

3. Tell App Service how to start the server:

   ```sh
   az webapp config set --resource-group <resource-group> --name <web-app> --startup-file "dotnet McpServer.dll" --output none
   ```

4. Deploy the zip:

   ```sh
   az webapp deploy --resource-group <resource-group> --name <web-app> --src-path publish.zip --type zip
   ```

   The server needs its settings (section 6) before it can start, so for now you may see "Starting the site..." repeat. That's expected: the files are deployed. Press Ctrl+C if it keeps going. Go straight on to section 6: until its settings are in, the app keeps restarting, and each restart uses some of the free plan's daily CPU quota.

To deploy a new version later, delete the `publish` folder and `publish.zip`, so no stale files get into the zip, then run steps 1, 2 and 4 again. The output ends with `"status": "RuntimeSuccessful"` when the new version has started.

## 6. Configure the web app and test it

First we run the server with a static token, exactly as on your own machine. That proves the app, the firewall and the database work before Entra comes in.

On Azure the server reads its settings from the web app's **app settings**, not from `.env` or user-secrets: it runs in Production, where it ignores both. App Service passes each app setting to the server as an environment variable, and .NET reads a double underscore as the `:` in a setting's name, so `ConnectionStrings__Trading` becomes `ConnectionStrings:Trading`. Changing a setting restarts the app.

App Service encrypts app settings at rest, but anyone with enough access to the web app in Azure can read them. Ideally the `mcp_reader` password and the token would live in **Azure Key Vault**, with the app settings only pointing to them. We don't use Key Vault here because it charges for every operation: only a few cents, but this guide stays within the free tiers. For production, see [Before you go to production](#before-you-go-to-production).

1. If this is still the terminal from section 2, `MCP_READER_PASSWORD` is already set: skip to step 2. Otherwise put the `mcp_reader` password back in it, from your password manager. The command waits for the password, as in section 2: paste it and press Enter. Nothing shows on screen.

   Windows (PowerShell):

   ```powershell
   $secure = Read-Host 'mcp_reader password' -AsSecureString
   $env:MCP_READER_PASSWORD = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure))
   ```

   macOS / Linux:

   ```sh
   read -s MCP_READER_PASSWORD && export MCP_READER_PASSWORD
   ```

2. Make a token for testing. You delete it again in step 7.

   Windows (PowerShell):

   ```powershell
   $env:MCP_TOKEN = [guid]::NewGuid().ToString('N') + [guid]::NewGuid().ToString('N')
   ```

   macOS / Linux:

   ```sh
   export MCP_TOKEN=$(openssl rand -hex 32)
   ```

   Check that both variables are set in this terminal. These commands show each one's length, not its value:

   Windows (PowerShell):

   ```powershell
   $env:MCP_READER_PASSWORD.Length
   $env:MCP_TOKEN.Length
   ```

   macOS / Linux:

   ```sh
   echo ${#MCP_READER_PASSWORD} ${#MCP_TOKEN}
   ```

   The token should be 64. If either length is 0, set that variable again before step 3. The server stops at startup if a setting is empty, App Service restarts it again and again, and on the free plan that soon uses up the day's CPU quota (see [Azure troubleshooting](azure-troubleshooting.md#the-web-app-says-403-site-disabled-or-this-web-app-is-stopped)).

3. Set the app settings. `--output none` matters: without it, `az` prints every setting, password included. Replace `<sql-server>`, `<app-host>` and the other names:

   Windows (PowerShell):

   ```powershell
   az webapp config appsettings set --resource-group <resource-group> --name <web-app> --output none --settings "ConnectionStrings__Trading=Server=tcp:<sql-server>.database.windows.net,1433;Database=TradingDemo;User ID=mcp_reader;Password=$env:MCP_READER_PASSWORD;Encrypt=True;Connect Timeout=60" "Mcp__Tokens__local=$env:MCP_TOKEN" "AllowedHosts=<app-host>"
   ```

   macOS / Linux:

   ```sh
   az webapp config appsettings set --resource-group <resource-group> --name <web-app> --output none --settings "ConnectionStrings__Trading=Server=tcp:<sql-server>.database.windows.net,1433;Database=TradingDemo;User ID=mcp_reader;Password=$MCP_READER_PASSWORD;Encrypt=True;Connect Timeout=60" "Mcp__Tokens__local=$MCP_TOKEN" "AllowedHosts=<app-host>"
   ```

   `AllowedHosts` is the Default domain from section 3, without `https://`. A request for any other host name gets a 400 response.

   Keep the token's name, `local` (in `Mcp__Tokens__local`): row-level security gives that name every client, and a token with any other name finds no data.

4. Turn on **HTTPS only** and require TLS 1.2. Without HTTPS only, a client that connects with `http://` sends its token unencrypted, and a redirect doesn't help: the token has already been sent.

   ```sh
   az webapp update --resource-group <resource-group> --name <web-app> --https-only true --output none
   az webapp config set --resource-group <resource-group> --name <web-app> --min-tls-version 1.2 --output none
   ```

5. Check the settings. This shows each one's name and length, not its value:

   ```sh
   az webapp config appsettings list --resource-group <resource-group> --name <web-app> --query "[].{name:name, length:length(value)}" -o table
   ```

   You should see `ConnectionStrings__Trading`, `Mcp__Tokens__local` with a length of 64, and `AllowedHosts`. A length of 0 means the variable was empty when you ran step 3: set it again and repeat step 3.

6. Test it. The app restarts after a settings change, and the free plan and the serverless database both wake slowly, so the first request can take a minute.

   Windows (PowerShell), with `curl.exe` rather than `curl` (in Windows PowerShell, `curl` runs a different command):

   ```powershell
   curl.exe -i https://<app-host>/health
   npx @modelcontextprotocol/inspector --cli https://<app-host>/mcp --header "Authorization: Bearer $env:MCP_TOKEN" --method tools/call --tool-name get_dataset_info
   ```

   macOS / Linux:

   ```sh
   curl -i https://<app-host>/health
   npx @modelcontextprotocol/inspector --cli https://<app-host>/mcp --header "Authorization: Bearer $MCP_TOKEN" --method tools/call --tool-name get_dataset_info
   ```

   `/health` should return `{"status":"ok"}`. The tool call should return 50 instruments, about 300 accounts and about 15,000 trades: the exact numbers are random and depend on the date you loaded the data. Without Node.js, skip the second command: the VS Code test at the end of the Entra guide proves the same thing.

   If the tool call fails, watch the server's log while you try again:

   ```sh
   az webapp log tail --resource-group <resource-group> --name <web-app>
   ```

   The server's startup check names the problem, for example a login failure (wrong `mcp_reader` password) or a connection blocked by the firewall (section 4).

7. It works. Now remove the static token: from here on, Entra decides who gets in.

   ```sh
   az webapp config appsettings delete --resource-group <resource-group> --name <web-app> --setting-names Mcp__Tokens__local --output none
   ```

## 7. Switch to Entra ID sign-in

Follow [guide 5](05-entra-id.md). It registers the server with Entra, switches the web app to Entra mode, and ends with VS Code signing you in and Copilot answering from the Azure database.

## The first call after a quiet spell

The free database pauses after about an hour without use, and the free web app unloads too. The first request after that takes up to a minute, and can fail once with error 40613 while the database resumes. The server tells the model to wait and ask again, so Copilot usually retries by itself. If it doesn't, ask again.

## Optional: auditing and ledger digests

Two settings make the audit trail stronger. Both can cost a little beyond the free tiers.

- **Azure SQL auditing.** Open the SQL server, then **Security** → **Auditing**, and send the records to a Log Analytics workspace or a storage account. Azure SQL then records every query and procedure call itself, whoever runs it. The project's own audit log covers the stored procedures; this also covers direct queries and administrator activity.
- **Automatic digest storage for the ledger.** Open the database, then **Security** → **Ledger**, and turn on automatic digest storage. Azure SQL then saves the audit log's hash chain to immutable storage. Without a saved digest, someone with full control of the database server can drop the database, rebuild it and replay a doctored history, and nothing detects it.

## Clean up

When you've finished with the demo:

1. Delete the resource group. This deletes the database, the server, the web app and the plan. It asks you to confirm:

   ```sh
   az group delete --name <resource-group>
   ```

   Also run `az group list -o table` and look for empty groups named `DefaultResourceGroup-…`: see [Azure troubleshooting](azure-troubleshooting.md#empty-defaultresourcegroup-groups-appear).
2. Delete the app registration, as described at the end of the [Entra guide](05-entra-id.md#clean-up).
3. Delete the `publish` folder and `publish.zip`, and sign out of the Azure CLI with `az logout`.

## Before you go to production

This project is a demo. Before putting an MCP server like this in front of a real database, work through this list:

- **Map real users to their clients.** Row-level security is in place, but the demo's mapping is fixed by the data generator. In production, keep `trading.CallerClient` in step with your source of truth, such as the CRM's client assignments. The database trusts the server to set the caller, so anyone with the `mcp_reader` password can claim to be anyone. To have the database check the user's identity itself, connect as the user with the Entra on-behalf-of flow.
- **Decide what data may reach the model.** Tool results go to whichever model the host uses. With a cloud model, client names and holdings leave your boundary. Mask or pseudonymise personal data, leave it out of tool results, or use a local model.
- **Remove the database password.** Connect to Azure SQL with a managed identity, and keep any remaining secrets in Key Vault.
- **Give admins just-in-time access, not standing access.** In production, nobody keeps a permanent route into the database. An admin asks for access, gets it for a set time (an hour, say), and then loses it. With Azure SQL auditing on (see [Optional: auditing and ledger digests](#optional-auditing-and-ledger-digests)), everything they do in that time is recorded. On Azure, make a group the SQL server's Microsoft Entra admin, and use Microsoft Entra Privileged Identity Management (PIM) to make admins eligible members of that group, with approval required to activate. PIM needs Microsoft Entra ID P2 or Microsoft Entra ID Governance licences. Add a firewall rule for each session and remove it afterwards, as at the end of the Entra guide. Once the server connects with a managed identity, turn on Microsoft Entra-only authentication, so the `tradingadmin` SQL login stops working too.
- **Keep model traffic off the system the business runs on.** Point the server at a separate copy of the data. A read-only replica won't work as it stands: each read procedure writes its own rows to `trading.AuditLog` and `trading.AuditLogClient`, and a replica refuses writes. Either keep a writable reporting copy, or send those rows somewhere else.
- **Cap what the MCP user can use.** On SQL Server, put `mcp_reader` in a Resource Governor workload group with a CPU limit, so a runaway agent, or someone with its password, can't slow the database down for everyone else. Azure SQL Database has no Resource Governor: there, the server's rate limit and query timeout, and the service tier's own limits, do that job.
- **Lock down the database network.** Disable public access and connect from App Service through a private endpoint. This needs VNet integration, which requires the Basic plan or above. If the database stays public, allow only the App Service's outbound IP addresses, plus an admin's machine only while they need it. Don't turn on **Allow Azure services and resources to access this server**: it lets in every Azure customer's resources, not just your app.
- **Lock down who can reach the server.** If your users work from known networks, allow only those addresses with App Service access restrictions. If they're all in a few countries, a geo-filter on Azure Front Door's WAF, or Cloudflare, blocks the rest of the world before requests reach the app. Treat it as a noise filter, not a security control: a VPN gets around it, and it blocks your own users when they travel.
- **Ship logs and audit data off the server.** Send logs to Application Insights or Log Analytics. Remember that the audit log records the arguments, such as names searched for, so treat it as sensitive.
- **Use short-lived tokens.** The local static tokens never expire. Use Entra ID, so tokens expire and access can be revoked centrally.
- **Deploy from a pipeline, not a laptop.** Build and deploy with GitHub Actions (the `azure/webapps-deploy` action), signing in to Azure with OpenID Connect, so no password or publish profile is stored in GitHub. Every deploy is then built from a known commit and recorded.

[^tls]: **Why TLS 1.2 and not 1.3?** TLS 1.3 is stronger, but it doesn't fit how this guide connects. The server's connection string uses `Encrypt=True`. In that mode, SQL Server's protocol (TDS 7.x) sets up TLS inside its own opening messages, and that only goes up to TLS 1.2. TLS 1.3 needs `Encrypt=Strict`, which uses TDS 8.0: TLS starts first, as with HTTPS, and everything else runs inside it. So with the minimum set to 1.3 and nothing else changed, the server can't connect. Switching would also change every `sqlcmd` command in this guide, and Windows 10 doesn't support TLS 1.3 at all, so many readers would get stuck in section 2. TLS 1.2 with the modern ciphers Azure SQL offers is still secure, so we chose the setting that works for everyone. For TLS 1.3 in production, set `Encrypt=Strict` in the connection string, check every client that connects supports TLS 1.3, then raise the minimum to 1.3.
