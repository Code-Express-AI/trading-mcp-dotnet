# Before you go to production

This project is a demo. The guides run it on your own machine and on Azure's free tier, with invented data. Before putting an MCP server like this in front of a real database, work through this list. It covers running the system for real, not only the day it goes live: the last two sections only matter once it's running.

The headings are the six functions of the [NIST Cybersecurity Framework (CSF) 2.0](https://www.nist.gov/cyberframework), borrowed to organize the list. That doesn't mean the project follows or meets CSF. The examples are for Azure, where the guides deploy, but the same ideas apply wherever you host the server.

## Govern

- **Decide what data may reach the model.** Tool results go to whichever model the host uses. With a cloud model, client names and holdings leave your boundary. Mask or pseudonymise personal data, leave it out of tool results, or use a local model.
- **Decide what the audit ledger keeps, and for how long.** `trading.AuditLog` and `trading.AuditLogClient` are append-only ledger tables, so nothing in them can be erased, including tool arguments such as the names people searched for. Records a firm must keep by law are usually exempt from the right to erasure (GDPR Article 17(3)(b)), but it's a choice to make and write down. The ledger can't be trimmed either, so it only grows: plan for that, for example with a new database for each period.
- **Keep one app identity, not a database user per person.** The server connects as one identity, and the database trusts it to say who's asking. That keeps connection pooling working, and people are added and removed in Entra and `trading.CallerClient`, not as database users. A database user per person would also let each of them connect directly, skipping the server's argument checks, rate limit and audit row. The catch: anyone with the app identity's credentials can claim to be anyone, which is why it should be a managed identity with no password. If the database itself must prove who asked, connect as the signed-in user with the Entra on-behalf-of flow, and accept losing those benefits.
- **Give admins just-in-time access, not standing access.** Nobody keeps a permanent route into the database. An admin asks for access, gets it for a set time (an hour, say), and then loses it. With Azure SQL auditing on (see [Optional: auditing and ledger digests](110-azure-deployment.md#optional-auditing-and-ledger-digests)), everything they do in that time is recorded. On Azure, make a group the SQL server's Microsoft Entra admin, and use Microsoft Entra Privileged Identity Management (PIM) to make admins eligible members of that group, with approval required to activate. PIM needs Microsoft Entra ID P2 or Microsoft Entra ID Governance licences. Add a firewall rule for each session and remove it afterwards, as at the [end of the Entra guide](120-entra-id.md#11-remove-your-own-firewall-rule). The server signs in with a managed identity, so you can also turn on Microsoft Entra-only authentication: then the SQL admin login stops working too.
- **Know which MCP servers people run.** An MCP server someone sets up on their own, with their own database login, skips every layer described here. Keep a list of approved servers, and agree how a new one gets added.

## Identify

- **Map real users to their clients.** Row-level security is in place, but the demo's mapping is fixed by the data generator. In production, keep `trading.CallerClient` in step with your source of truth, such as the CRM's client assignments.
- **Keep model traffic off the system the business runs on.** Point the server at a separate copy of the data. A read-only replica won't work as it stands: each read procedure writes its own rows to `trading.AuditLog` and `trading.AuditLogClient`, and a replica refuses writes. Either keep a writable reporting copy, or send those rows somewhere else.

## Protect

- **Keep passwords out of it.** Connect to the database with a managed identity, as the [Azure guide](110-azure-deployment.md#4-let-the-web-app-reach-the-database) does, and keep any secret you can't avoid in Key Vault.
- **Remove setup access.** Delete any firewall rule added for your own machine during setup, as the Entra guide's last step does.
- **Cap what the MCP user can use.** On SQL Server, put the server's database user (`mcp_reader`) in a Resource Governor workload group with a CPU limit, so a runaway agent, or someone with its password, can't slow the database down for everyone else. Azure SQL Database has no Resource Governor: there, the server's rate limit and query timeout, and the service tier's own limits, do that job.
- **Lock down the database network.** Disable public access and connect from App Service through a private endpoint. This needs VNet integration, which requires the Basic plan or above. If the database stays public, allow only the App Service's outbound IP addresses, plus an admin's machine only while they need it. Don't turn on **Allow Azure services and resources to access this server**: it lets in every Azure customer's resources, not just your app.
- **Lock down who can reach the server.** If your users work from known networks, allow only those addresses with App Service access restrictions. If they're all in a few countries, a geo-filter on Azure Front Door's WAF, or Cloudflare, blocks the rest of the world before requests reach the app. Treat it as a noise filter, not a security control: a VPN gets around it, and it blocks your own users when they travel.
- **Use short-lived tokens.** The local static tokens never expire. Use Entra ID, so tokens expire and access can be revoked centrally.
- **Deploy from a pipeline, not a laptop.** Build and deploy with GitHub Actions (the `azure/webapps-deploy` action), signing in to Azure with OpenID Connect, so no password or publish profile is stored in GitHub. Every deploy is then built from a known commit and recorded.

## Detect

- **Ship logs and audit data off the server.** Send logs to Application Insights or Log Analytics. Remember that the audit log records the arguments, such as names searched for, so treat it as sensitive.
- **Alert on unusual reads.** The local setup has one alert rule: a caller who reads more than 30 different clients in 10 minutes ([soc-alerts.yaml](../docker/grafana/soc-alerts.yaml)). It reads the audit log through the `soc` views, as the `soc_reader` user ([05_soc.sql](../sql/05_soc.sql)). Point your own monitoring at the same views, and set the threshold from how people really use the server.
- **Keep the ledger's digests out of the admins' reach.** Turn on automatic digest storage (see [Optional: auditing and ledger digests](110-azure-deployment.md#optional-auditing-and-ledger-digests)). Without a saved digest, someone with full control of the database server can rebuild the audit log with a doctored history, and nothing detects it.

## Respond

- **Decide who receives an alert, and what they do first.**
- **Know how to cut a caller off.** For a person, remove their assignment to the app in Entra, or disable their account. For a service client, remove its app role. For a static token, delete it from the server's settings and restart the server. An Entra access token already issued keeps working until it expires. For a trader, also delete their rows in `trading.CallerClient`: from then on they see no client data, even with a valid token. Compliance callers see every client without any rows, so for them the token's lifetime is the limit.

## Recover

- **Test a restore.** Azure SQL keeps automatic backups and can restore the database to a point in time, as a new database. Try it once before you need it.
- **Check the ledger before trusting the audit log after an incident.** Verify it against the stored digests with `sys.sp_verify_database_ledger_from_digest_storage`. If it doesn't verify, the audit log has been changed.
