# Azure troubleshooting

Problems we hit while following [guide 4](100-azure-deployment.md), and how to get past them. Most come from a brand-new Azure account: free-trial subscriptions start with almost no quota, and the portal's error messages don't say so plainly. If your subscription is a few months old and pay-as-you-go, you'll probably never see most of these. The portal and its error messages change from time to time, so if yours look different, look for the nearest match.

**Watch the pricing plan.** When you change almost anything on the web app's **Basics** tab, such as the region or the App Service plan, the portal quietly switches **Pricing plan** from **Free F1** to a paid plan. Each time you go back to Basics, check that it still says **Free F1 (1 GB memory)**. Before you click **Create**, check that the **Review + create** tab says **Free sku** and **Estimated price - Free**. If it shows a price, go back and pick Free F1 again.

![Review + create: Free sku, Estimated price - Free](images/azure/app-08-review.png)

## Creating the web app fails with "Operation cannot be completed without additional quota"

You click **Create** on the web app's **Review + create** tab, and get:

> Operation cannot be completed without additional quota. Current Limit (F1 App Service instances): 0

![Create Web App fails: Current Limit (F1 App Service instances): 0](images/azure/fix-01-quota-error.png)

The subscription isn't allowed any App Service plans in that region, not even free ones. When we checked in December 2026, a new free-trial subscription had none in any region.

### 1. Check whether your subscription is a free trial

On the portal home page, a banner like **€182.31 in credits remaining** with an **Upgrade to pay-as-you-go** button means it is. To confirm the quota, open **Usage + quotas** on the subscription, set the provider to **App Service**, and type `f1` in the search box. **F1 VMs** with a red warning sign means a limit of 0.

![Usage + quotas: F1 VMs in France Central, with a warning sign](images/azure/fix-02-usage-quotas-f1.png)

If you hover over **troubleshoot** next to a row, a free trial says **Ineligible for quota adjustment**: you can't ask for more until you upgrade.

![My quotas: F1 VMs 0 of 0 in every region, Ineligible for quota adjustment](images/azure/fix-03-ineligible.png)

### 2. Upgrade to pay-as-you-go

Upgrading keeps your remaining free credit until it expires, and the free services stay free. You only pay for paid services you create, and this guide creates none.

1. On the portal home page, click **Upgrade to pay-as-you-go** (or the **Upgrade** button at the top).
2. Leave the subscription name as it is, choose **Basic - Included** as the support plan, and click **Upgrade now**.

   ![Upgrade page with the Basic support plan](images/azure/fix-07-upgrade.png)

3. Set a budget, so you hear about any charge early. Open the subscription, then **Cost Management** → **Budgets** → **Add**. Give it a name and an amount, such as 20 in your currency, and add email alerts at 50% and 100%.

   ![Budgets, with a 20 euro budget](images/azure/fix-08-budget.png)

### 3. Pick a region that has quota

Upgrading doesn't give every region quota straight away. To see which regions have some, use the **Quotas** page:

1. If the Quotas page says **The selected provider is not registered**, register it first. Open the subscription, then **Settings** → **Resource providers**, search for `Microsoft.Quota`, select it and click **Register**. Wait until it says **Registered**.

   ![Resource providers: registering Microsoft.Quota](images/azure/fix-04-register-quota-provider.png)

2. Open the Quotas page at [https://aka.ms/azure-quota](https://aka.ms/azure-quota) (or search the portal for **Quotas**) and select **My quotas**. Set **Provider** to **App Service** and **Region** to **All**.
3. Look at two rows for each region: **F1 VMs** and **Total Regional VMs** (type `total` in the search box to find the second). You need a region where **both** have a limit above 0. A region with F1 at `0 of 30` but Total Regional VMs at `0 of 0` still fails, even though the banner calls the total "informational only".
4. Go back to the web app's **Basics** tab, change **Region** to one with quota, create a new Linux plan there (the plan's region must match), and set **Pricing plan** back to **Free F1 (1 GB memory)**: changing the region switches it to a paid plan. Then create the web app again, after checking that **Review + create** says **Free sku**. The web app and the database don't have to be in the same region.

For example, when we checked in December 2026, a newly upgraded subscription had quota in Sweden Central but none in France Central. That changes over time and from one subscription to the next: the Quotas page is the source of truth.

### Asking for more quota

You can click the pencil under **Request adjustment** and ask for a higher limit. A free trial is refused straight away, and on pay-as-you-go a request can be refused automatically or turned into a support ticket. Microsoft's reply to ours said it would take up to two business days. Picking a region that already has quota is quicker.

![New Quota Request for F1 VMs in North Europe](images/azure/fix-05-quota-request.png)

## Creating the web app fails with "The selected region is currently not accepting new customers"

> Resource '…' was disallowed by Azure: The selected region is currently not accepting new customers

![Create Web App fails: the selected region is currently not accepting new customers](images/azure/fix-06-region-not-accepting.png)

Some regions are full for new subscriptions, even when the Quotas page shows a limit. Pick another region with quota (see above) and try again. We hit this in West Europe in December 2026.

## A firewall rule doesn't save

You add a rule under the SQL server's **Security** → **Networking** → **Firewall rules**, click **Save**, and get **Failed to update server firewall rules** (http error 400). Or the save seems to work, but the rule is gone when you reload the page.

![Failed to update server firewall rules, http error 400](images/azure/fix-09-firewall-rule-error.png)

We hit this with a rule named `app-swedencentral-range`. The same rule named `app-swedencentral-rng` saved. If a rule won't save, try a shorter name without words like `range`, and always reload the page to check your rules are still there. The CLI commands in [guide 4](100-azure-deployment.md#4-let-the-web-app-reach-the-database) avoid the problem.

## sqlcmd fails with error 40613: "Database is not currently available"

The free database is serverless and pauses when it isn't used. The first connection wakes it, which takes up to a minute, and can fail once with 40613. Wait a minute and run the command again.

The MCP server handles this too: it tells the model the database is starting up and to ask again in a minute.

## sqlcmd fails with error 40615: "Client with IP address … is not allowed"

The database firewall doesn't know your current address. Your home or office IP address can change from one day to the next, and the rule you added when you created the database only allows the old one. The error message shows your new address. Add a rule for it, replacing `<resource-group>`, `<sql-server>` and `<your-ip>`:

```sh
az sql server firewall-rule create --resource-group <resource-group> --server <sql-server> --name ClientIp-new --start-ip-address <your-ip> --end-ip-address <your-ip> --output none
```

Wait a minute or two and try again. Then delete the rule for your old address: open the SQL server, then **Security** → **Networking**, and click the bin next to the old `ClientIp-…` rule, then **Save**.

## sqlcmd fails with error 18456: "Login failed"

Wrong user name or password. Check the password's length without showing it:

Windows (PowerShell):

```powershell
$env:SQLCMDPASSWORD.Length
```

macOS / Linux:

```sh
echo ${#SQLCMDPASSWORD}
```

If the length is wrong, set the variable again. When copying a password, select it all: double-clicking selects only part of a password that contains symbols. Still failing? Reset the admin password on the SQL server's **Overview** page.

## The web app says "403 Site Disabled" or "This web app is stopped"

The Free F1 plan gives the web app 60 minutes of CPU time a day. When they're used up, Azure stops the app until the quota resets at 00:00 UTC. Check:

```sh
az webapp show --resource-group <resource-group> --name <web-app> --query "{state:state, usage:usageState}" -o table
```

`Exceeded` under usage means the day's quota has run out.

The usual cause is a server that stops at startup. If a setting is empty or wrong, such as the token or the `mcp_reader` password, the server stops with an error, App Service starts it again, and every restart uses CPU time. That can use up the whole day's quota in minutes, and again just after the reset.

So fix the settings before the quota resets:

1. Check the lengths of `MCP_READER_PASSWORD` and `MCP_TOKEN` in your terminal, as in [guide 4, section 6, step 2](100-azure-deployment.md#6-configure-the-web-app-and-test-it). Set any that are empty.
2. Run steps 3 and 5 of that section again.
3. After the reset, watch the log while the app starts. The server's startup error names anything still wrong:

   ```sh
   az webapp log tail --resource-group <resource-group> --name <web-app>
   ```

If you can't wait for the reset, move the app to a paid plan for a few hours: open the web app, then **Scale up (App Service plan)**, and choose **Basic B1**. B1 has no CPU quota but charges by the hour, so switch back to **Free F1** as soon as you're done.

## Empty DefaultResourceGroup groups appear

Each attempt to create the web app can leave an empty resource group behind, named `DefaultResourceGroup-` and a region code, such as `DefaultResourceGroup-PAR` for France Central. List your groups:

```sh
az group list --query "[].{name:name, location:location}" -o table
```

Check that a group is empty before deleting it:

```sh
az resource list --resource-group DefaultResourceGroup-PAR -o table
```

If it lists nothing, delete it:

```sh
az group delete --name DefaultResourceGroup-PAR --yes --no-wait
```

Only delete groups you've checked. On an older subscription, a `DefaultResourceGroup-…` group may hold workspaces that other services use.

## On Windows, `az login` says "That Microsoft account doesn't exist"

The Windows sign-in dialog doesn't work with some work accounts. Make `az login` use your browser instead:

```powershell
az config set core.enable_broker_on_windows=false
az login
```

## The Azure CLI prints "SyntaxWarning: invalid escape sequence"

Some versions of the Azure CLI print this warning when they run on a newer version of Python. It's harmless: the command still works.
