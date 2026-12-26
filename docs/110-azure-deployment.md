# Deploy to Azure

This is the guide for the *Azure* chapter of the video. <!-- Add the link with the chapter's timestamp once the video is published. -->

It's optional: nothing in the other chapters needs it, except [Entra ID](120-entra-id.md), which builds on it. We put the trading demo on Azure: the database on **Azure SQL Database**, the MCP server on **Azure App Service**. The server signs in to the database with a **managed identity**, so there's no database password to leak. The Entra guide then replaces the bearer token too: VS Code signs you in with your Microsoft account, and Copilot answers questions from the cloud copy.

This guide assumes you know .NET but have never used Azure. You don't need much SQL: every command is given in full. We go click by click, with a screenshot for each step, because the Azure portal has a lot of options and most of them don't matter here. When a screen has settings we don't mention, leave them as they are.

Everything fits Azure's free tiers: the [Azure SQL Database free offer](https://learn.microsoft.com/azure/azure-sql/database/free-offer) and the App Service **Free (F1)** plan. The portal changes from time to time, so if a label has moved, look for the nearest match.

> **New Azure account?** A brand-new free account can't create the web app in section 3: its App Service quota is zero. [Azure troubleshooting](azure-troubleshooting.md) explains the fix: you'll need to upgrade to pay-as-you-go, but don't worry, everything we select stays within the free tiers. Read it before you start, and save yourself some time figuring out why you can't create a new App Service.

**Contents**

- [Before you start](#before-you-start)
- [1. Create the database](#1-create-the-database)
- [2. Create the tables and load the data](#2-create-the-tables-and-load-the-data)
- [3. Create the web app](#3-create-the-web-app)
- [4. Let the web app reach the database](#4-let-the-web-app-reach-the-database)
- [5. Configure the web app](#5-configure-the-web-app)
- [6. Deploy the server and test it](#6-deploy-the-server-and-test-it)
- [7. Switch to Entra ID sign-in](#7-switch-to-entra-id-sign-in)
- [The first call after a quiet spell](#the-first-call-after-a-quiet-spell)
- [Optional: auditing and ledger digests](#optional-auditing-and-ledger-digests)
- [Clean up](#clean-up)
- [Before you go to production](#before-you-go-to-production)

## Before you start

You need:

- An Azure account where you're the owner of the subscription.
- The .NET 11 SDK and this repository, as in the earlier guides.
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

Pick your names before you start and write them down. The screenshots show the names we used, which end in the region. Some were taken with an earlier version of the project, so where a screenshot and the text differ, follow the text:

| What | Name in this guide | Notes |
|---|---|---|
| Resource group | `rg-trading-demo` | A folder for everything below. Deleting it deletes the lot |
| SQL server | `sql-trading-demo-<your initials>` | Must be unique across all of Azure |
| Database | `TradingDemo` | |
| SQL admin login | `tradingadmin` | |
| App Service plan | `asp-trading-demo` | |
| Web app | `app-trading-demo` | Also the name of its managed identity, and so of its database user |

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
   - **Authentication method**: **Use both SQL and Microsoft Entra authentication**. You load the data with the SQL admin login, and sign in with Entra once, in section 4, to give the web app its access.
   - **Set Microsoft Entra admin**: click **Set admin** and pick your own account. Section 4 needs it.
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

11. Click **Next : Security**. **Enable Microsoft Defender for SQL**: **Not now**. Leave **Ledger** as **Not configured**: it would make every table a ledger table, and the project's scripts already create the two ledger tables they need, for the audit log. To store the digests of those ledger tables in immutable storage (Azure Blob Storage), see [Optional: auditing and ledger digests](#optional-auditing-and-ledger-digests).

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

3. Make a password for `mcp_reader`, the locked-down user the server signs in as on your own machine. The scripts create it here too, but on Azure nobody uses it: the server signs in with its managed identity, and section 6 shuts `mcp_reader` out. So make a random password, and don't save it:

   Windows (PowerShell):

   ```powershell
   $env:MCP_READER_PASSWORD = 'Tr-' + [guid]::NewGuid().ToString('N')
   ```

   macOS / Linux:

   ```sh
   export MCP_READER_PASSWORD="Tr-$(openssl rand -hex 16)"
   ```

   The `Tr-` prefix meets Azure SQL's password rules (upper case, lower case, digits and a symbol).

4. Run the scripts. `02_security.sql` reads `MCP_READER_PASSWORD` and stops if it isn't set. Keep the quotes round the file list: PowerShell splits it at the commas otherwise.

   ```sh
   sqlcmd -S tcp:<sql-server>.database.windows.net,1433 -d TradingDemo -U tradingadmin -b -v SOC_READER_PASSWORD="" -i "sql/01_schema.sql,sql/02_security.sql,sql/03_procedures.sql,sql/04_added_tables.sql,sql/05_soc.sql"
   ```

   You should see one message, that the `soc_reader` user was not created. That's expected: it's for the local monitoring dashboard, which we don't deploy, so we leave its password empty.

   If it stops with "MCP_READER_PASSWORD is not set", `01_schema.sql` has already run. Set the variable (step 3), then run the command again without `sql/01_schema.sql,`.

5. Check that the stored procedures are there:

   ```sh
   sqlcmd -S tcp:<sql-server>.database.windows.net,1433 -d TradingDemo -U tradingadmin -Q "SELECT COUNT(*) AS procedures FROM sys.procedures"
   ```

   You should see `12`, or more if you've added your own tools.

6. Load the data. The data generator reads its connection string from `TRADING_DB_CONNECTION`, which we build from the password already in `SQLCMDPASSWORD`:

   Windows (PowerShell):

   ```powershell
   $env:TRADING_DB_CONNECTION = "Server=tcp:<sql-server>.database.windows.net,1433;Database=TradingDemo;User ID=tradingadmin;Password=$env:SQLCMDPASSWORD;Encrypt=True;Connect Timeout=60"
   dotnet run --project DataGenerator -- --reset --all
   ```

   macOS / Linux:

   ```sh
   export TRADING_DB_CONNECTION="Server=tcp:<sql-server>.database.windows.net,1433;Database=TradingDemo;User ID=tradingadmin;Password=$SQLCMDPASSWORD;Encrypt=True;Connect Timeout=60"
   dotnet run --project DataGenerator -- --reset --all
   ```

   `--all` also embeds the KYC notes, so they can be searched by meaning. The first time, it downloads the embedding model (about 90 MB) into `.cache`; section 6 deploys that folder with the server. Loading takes a few minutes over the internet. It prints the row counts, then `Done. … KYC notes can now be searched by meaning.`

Never add `TrustServerCertificate=True` to an Azure SQL connection string. Azure has a proper certificate, so leave certificate checking on.

## 3. Create the web app

The web app is where the MCP server runs.

1. Go back to the portal home page (click **Microsoft Azure** at the top left). Under **Create a resource**, click **Web App**.

   ![Portal home page, with Web App under Create a resource](images/azure/app-01-portal-home.png)

2. On the **Basics** tab:
   - **Resource group**: pick `rg-trading-demo` from the list. Don't click **Create new**.
   - **Name**: `app-trading-demo`. With **Secure unique default hostname** on (the default), Azure adds a random suffix to the address, so the name needn't be unique.
   - **Publish**: **Code**.
   - **Runtime stack**: **.NET 11 (STS)**.
   - **Operating System**: **Linux**.
   - **Region**: the same region as the database if you can. On a new account, that region may have no quota: see [Azure troubleshooting](azure-troubleshooting.md#creating-the-web-app-fails-with-operation-cannot-be-completed-without-additional-quota). The web app and the database can be in different regions; ours ended up in Sweden Central with the database in France Central.

   ![Basics tab: .NET 11 (STS) on Linux, in Sweden Central](images/azure/app-01b-runtime.png)

3. **Linux Plan**: click **Create new**, enter `asp-trading-demo` and click **OK**.

   ![New App Service Plan name box](images/azure/app-02-new-plan.png)

4. **Pricing plan**: this defaults to a paid plan. Open the list and choose **Free F1 (1 GB memory)**. If Free F1 isn't in the list, click **Explore pricing plans** and pick it there. If you change the region or the plan afterwards, the portal switches this back to a paid plan, so choose Free F1 again.

   ![Pricing plan set to Free F1](images/azure/app-03-pricing-f1.png)

5. **Zone redundancy**: leave it **Disabled**. The region and the plans now look like this:

   ![Basics tab: the region, the new Linux plan and Free F1](images/azure/app-04-basics.png)

6. Click **Next : Database**. Leave it as it is: we already have a database.
7. Click **Next : Deployment**. **Continuous deployment**: **Disable**. Turning it on writes a GitHub Actions workflow into your fork and deploys on every push. For a demo, one deploy from the command line (section 6) is simpler. For production, see [Before you go to production](before-production.md).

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

Two things stand between the web app and the database: the firewall, and a database user.

### Open the firewall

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

### Give the web app a database user

A **managed identity** is an account in Entra ID that belongs to the web app. Azure looks after its credentials, so there's no password for us to store, leak or rotate.

1. Turn on the web app's managed identity. (In the portal: the web app, then **Settings** → **Identity** → **System assigned** → **On** → **Save**.)

   ```sh
   az webapp identity assign --resource-group <resource-group> --name <web-app> --output none
   ```

2. Put the web app's name in an environment variable. The identity has the same name.

   Windows (PowerShell):

   ```powershell
   $env:MCP_APP_IDENTITY = '<web-app>'
   ```

   macOS / Linux:

   ```sh
   export MCP_APP_IDENTITY='<web-app>'
   ```

3. Create the database user. Only a Microsoft Entra login can create a user for an Entra identity, so this command signs in with your `az login` account, the Entra admin you set in section 1, instead of `tradingadmin`:

   ```sh
   sqlcmd -S tcp:<sql-server>.database.windows.net,1433 -d TradingDemo --authentication-method ActiveDirectoryDefault -b -i sql/06_azure.sql
   ```

   No output means it worked. If you get error **40613** ("not currently available"), the database went to sleep while you set up the web app: wait a minute and run it again.

   [`06_azure.sql`](../sql/06_azure.sql) gives the web app the same rights as `mcp_reader`: it can run the `mcp` procedures, one by one, and can't touch a table.

4. Check that the user is there:

   ```sh
   sqlcmd -S tcp:<sql-server>.database.windows.net,1433 -d TradingDemo -U tradingadmin -Q "SELECT name, type_desc FROM sys.database_principals WHERE type = 'E'"
   ```

   You should see your web app's name, with the type `EXTERNAL_USER`.

## 5. Configure the web app

The settings go in before the server, so it starts properly the first time. We begin with a bearer token, as on your own machine. That proves the app, the firewall and the managed identity work before Entra comes in.

On Azure the server reads its settings from the web app's **app settings**, not from `.env` or user-secrets: it runs in Production, where it ignores both. App Service passes each app setting to the server as an environment variable, and .NET reads a double underscore as the `:` in a setting's name, so `ConnectionStrings__Trading` becomes `ConnectionStrings:Trading`. Changing a setting later restarts the app.

App Service encrypts app settings at rest, but anyone with enough access to the web app in Azure can read them. The connection string has no password in it, so the token is the only secret there, and the Entra guide removes it. If you keep any secret in production, put it in **Azure Key Vault**: see [Before you go to production](before-production.md).

1. Make a token for testing.

   Windows (PowerShell):

   ```powershell
   $env:MCP_TOKEN = [guid]::NewGuid().ToString('N') + [guid]::NewGuid().ToString('N')
   ```

   macOS / Linux:

   ```sh
   export MCP_TOKEN=$(openssl rand -hex 32)
   ```

2. Check that it's set in this terminal. This shows its length, not its value:

   Windows (PowerShell):

   ```powershell
   $env:MCP_TOKEN.Length
   ```

   macOS / Linux:

   ```sh
   echo ${#MCP_TOKEN}
   ```

   It should be 64. If it's 0, run step 1 again before step 3. With an empty token the server stops at startup, App Service restarts it again and again, and on the free plan that soon uses up the day's CPU quota (see [Azure troubleshooting](azure-troubleshooting.md#the-web-app-says-403-site-disabled-or-this-web-app-is-stopped)).

3. Set the app settings. `--output none` matters: without it, `az` prints every setting, token included. Replace `<sql-server>`, `<app-host>` and the other names:

   Windows (PowerShell):

   ```powershell
   az webapp config appsettings set --resource-group <resource-group> --name <web-app> --output none --settings "ConnectionStrings__Trading=Server=tcp:<sql-server>.database.windows.net,1433;Database=TradingDemo;Authentication=Active Directory Managed Identity;Encrypt=True;Connect Timeout=60" "Mcp__Tokens__local__Token=$env:MCP_TOKEN" "Mcp__Tokens__local__Role=Compliance" "AllowedHosts=<app-host>"
   ```

   macOS / Linux:

   ```sh
   az webapp config appsettings set --resource-group <resource-group> --name <web-app> --output none --settings "ConnectionStrings__Trading=Server=tcp:<sql-server>.database.windows.net,1433;Database=TradingDemo;Authentication=Active Directory Managed Identity;Encrypt=True;Connect Timeout=60" "Mcp__Tokens__local__Token=$MCP_TOKEN" "Mcp__Tokens__local__Role=Compliance" "AllowedHosts=<app-host>"
   ```

   Look at the connection string: `Authentication=Active Directory Managed Identity`, and no user name or password. There's nothing in it to steal.

   Every token needs a role, `Trader` or `Compliance`. With `Compliance`, this one sees every tool and every client.

   `AllowedHosts` is the Default domain from section 3, without `https://`. A request for any other host name gets a 400 response.

4. Turn on **HTTPS only** and require TLS 1.2. Without HTTPS only, a client that connects with `http://` sends its token unencrypted, and a redirect doesn't help: the token has already been sent.

   ```sh
   az webapp update --resource-group <resource-group> --name <web-app> --https-only true --output none
   az webapp config set --resource-group <resource-group> --name <web-app> --min-tls-version 1.2 --output none
   ```

5. Check the settings. This shows each one's name and length, not its value:

   ```sh
   az webapp config appsettings list --resource-group <resource-group> --name <web-app> --query "[].{name:name, length:length(value)}" -o table
   ```

   You should see `ConnectionStrings__Trading`, `Mcp__Tokens__local__Token` with a length of 64, `Mcp__Tokens__local__Role` and `AllowedHosts`. A length of 0 for the token means the variable was empty when you ran step 3: repeat steps 1 to 3.

## 6. Deploy the server and test it

1. Build the server for release. App Service runs Linux, so `--runtime linux-x64` leaves out the files for other systems:

   ```sh
   dotnet publish McpServer/McpServer.csproj --configuration Release --runtime linux-x64 --no-self-contained --output ./publish
   ```

2. Copy the embedding model into the output. The server needs it to search KYC notes by meaning, and looks for `.cache` in the folder it runs in.

   Windows (PowerShell):

   ```powershell
   Copy-Item .cache publish -Recurse
   ```

   macOS / Linux:

   ```sh
   cp -R .cache publish/
   ```

3. Zip the output. The zip must contain the files themselves, not a `publish` folder.

   Windows (PowerShell):

   ```powershell
   tar -a -c -f publish.zip -C publish .
   ```

   Don't use `Compress-Archive` in Windows PowerShell 5.1: it writes backslashes in the zip's paths, which App Service on Linux can't unpack, so the deploy fails.

   macOS / Linux:

   ```sh
   (cd publish && zip -r ../publish.zip .)
   ```

4. Tell App Service how to start the server:

   ```sh
   az webapp config set --resource-group <resource-group> --name <web-app> --startup-file "dotnet McpServer.dll" --output none
   ```

5. Deploy the zip. It's over 100 MB, mostly the model, so the upload can take a few minutes:

   ```sh
   az webapp deploy --resource-group <resource-group> --name <web-app> --src-path publish.zip --type zip
   ```

   When the new version has started, the output ends with `"status": "RuntimeSuccessful"`.

   Azure's free servers are built for comfort, not for speed. Ours was still printing `Starting the site...` after five minutes, so we got bored and checked the health endpoint, `https://<app-host>/health`, in a browser. It showed `{"status":"ok"}`: the server was already up. If yours is too, press Ctrl+C and carry on. That only stops the waiting, not the deployment. If it doesn't answer, look at the log, as in step 6.

6. Test it. The free plan and the serverless database both wake slowly, so the first request can take a minute.

   Windows (PowerShell), with `curl.exe` rather than `curl` (in Windows PowerShell, `curl` runs a different command):

   ```powershell
   curl.exe -i https://<app-host>/health
   npx @modelcontextprotocol/inspector --cli https://<app-host>/mcp --protocol-era modern --header "Authorization: Bearer $env:MCP_TOKEN" --method tools/call --tool-name get_dataset_info
   npx @modelcontextprotocol/inspector --cli https://<app-host>/mcp --protocol-era modern --header "Authorization: Bearer $env:MCP_TOKEN" --method tools/call --tool-name search_kyc_notes --tool-arg "question=source of funds concerns" --tool-arg clientName=Thompson
   ```

   macOS / Linux:

   ```sh
   curl -i https://<app-host>/health
   npx @modelcontextprotocol/inspector --cli https://<app-host>/mcp --protocol-era modern --header "Authorization: Bearer $MCP_TOKEN" --method tools/call --tool-name get_dataset_info
   npx @modelcontextprotocol/inspector --cli https://<app-host>/mcp --protocol-era modern --header "Authorization: Bearer $MCP_TOKEN" --method tools/call --tool-name search_kyc_notes --tool-arg "question=source of funds concerns" --tool-arg clientName=Thompson
   ```

   `/health` should return `{"status":"ok"}`. `get_dataset_info` should return 50 instruments, about 300 accounts and about 15,000 trades. `search_kyc_notes` should return notes about Giovanny and Tessie Thompson, which proves the embedding model was deployed too. Without Node.js, skip the two `npx` commands: the VS Code test at the end of the Entra guide proves the same thing.

   If a tool call fails, watch the server's log while you try again:

   ```sh
   az webapp log tail --resource-group <resource-group> --name <web-app>
   ```

   The server's startup check names the problem, for example a refused login for the managed identity (section 4, "Give the web app a database user") or a connection blocked by the firewall (section 4, "Open the firewall").

7. It works without a password, so shut out `mcp_reader`. Nobody needs it on Azure, and a login nobody needs is one more way in:

   ```sh
   sqlcmd -S tcp:<sql-server>.database.windows.net,1433 -d TradingDemo -U tradingadmin -Q "DENY CONNECT TO mcp_reader"
   ```

   Check that its password no longer works. If this is still the terminal from section 2, `MCP_READER_PASSWORD` is still set. (In a new terminal, skip this check.) The command puts it in `SQLCMDPASSWORD` for this one call.

   Windows (PowerShell):

   ```powershell
   $adminPassword = $env:SQLCMDPASSWORD
   $env:SQLCMDPASSWORD = $env:MCP_READER_PASSWORD
   sqlcmd -S tcp:<sql-server>.database.windows.net,1433 -d TradingDemo -U mcp_reader -Q "SELECT USER_NAME()"
   $env:SQLCMDPASSWORD = $adminPassword
   ```

   macOS / Linux:

   ```sh
   SQLCMDPASSWORD="$MCP_READER_PASSWORD" sqlcmd -S tcp:<sql-server>.database.windows.net,1433 -d TradingDemo -U mcp_reader -Q "SELECT USER_NAME()"
   ```

   It should say `Login failed for user 'mcp_reader'`. Then run step 6 again: the tools still work.

### Deploy a new version later

Delete the `publish` folder and `publish.zip`, so no stale files get into the zip, then run steps 1, 2, 3 and 5 again. If you've added a tool, first run `03_procedures.sql` and `04_added_tables.sql` again as in section 2, and `06_azure.sql` as in section 4: they're safe to run again.

### Try the web's own checks

Two requests that a firewall would let through. Both carry a valid token, so the token isn't what stops them.

**A web page calls the server.** Browsers send an `Origin` header that says which site is calling. The server is for AI assistants, not web pages, so it refuses with `403 Forbidden`.

Windows (PowerShell):

```powershell
curl.exe -i -X POST https://<app-host>/mcp -H "Authorization: Bearer $env:MCP_TOKEN" -H "Origin: https://evil.example"
```

macOS / Linux:

```sh
curl -i -X POST https://<app-host>/mcp -H "Authorization: Bearer $MCP_TOKEN" -H "Origin: https://evil.example"
```

**Somebody sends far too much.** A real tool call is a few hundred bytes. The server's limit is 64 KB, so 70,000 bytes gets `413 Payload Too Large`.

Windows (PowerShell):

```powershell
'a' * 70000 | Set-Content big.txt
curl.exe -i -X POST https://<app-host>/mcp -H "Authorization: Bearer $env:MCP_TOKEN" -H "MCP-Protocol-Version: 2026-07-28" -H "Content-Type: application/json" --data-binary "@big.txt"
Remove-Item big.txt
```

macOS / Linux:

```sh
head -c 70000 /dev/zero | tr '\0' 'a' | curl -i -X POST https://<app-host>/mcp -H "Authorization: Bearer $MCP_TOKEN" -H "MCP-Protocol-Version: 2026-07-28" -H "Content-Type: application/json" --data-binary @-
```

## 7. Switch to Entra ID sign-in

The database password is gone, but there's still a bearer token, and anyone who gets hold of it can use it. Follow the [Entra ID guide](120-entra-id.md) to get rid of that too. It registers the server with Entra, switches the web app to Entra mode, removes the token, and ends with VS Code signing you in and Copilot answering from the Azure database.

Don't delete the token before then: without one, and without Entra, the server won't start.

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
2. Delete the app registration, as described at the end of the [Entra guide](120-entra-id.md#clean-up).
3. Delete the `publish` folder and `publish.zip`, and sign out of the Azure CLI with `az logout`.

## Before you go to production

This guide runs on Azure's free tier, which limits what it can show: monitoring, Entra groups and private networking all need paid plans. Before putting an MCP server like this in front of a real database, work through [Before you go to production](before-production.md).

[^tls]: **Why TLS 1.2 and not 1.3?** TLS 1.3 is stronger, but it doesn't fit how this guide connects. The server's connection string uses `Encrypt=True`. In that mode, SQL Server's protocol (TDS 7.x) sets up TLS inside its own opening messages, and that only goes up to TLS 1.2. TLS 1.3 needs `Encrypt=Strict`, which uses TDS 8.0: TLS starts first, as with HTTPS, and everything else runs inside it. So with the minimum set to 1.3 and nothing else changed, the server can't connect. Switching would also change every `sqlcmd` command in this guide, and Windows 10 doesn't support TLS 1.3 at all, so many readers would get stuck in section 2. TLS 1.2 with the modern ciphers Azure SQL offers is still secure, so we chose the setting that works for everyone. For TLS 1.3 in production, set `Encrypt=Strict` in the connection string, check every client that connects supports TLS 1.3, then raise the minimum to 1.3.
