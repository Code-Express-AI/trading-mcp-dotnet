/* =====================================================================
   06_azure.sql - the database user for the MCP server's managed identity on Azure

   On Azure the server connects as its App Service's managed identity, so there's no password to leak or rotate.
   This script creates a database user for that identity and gives it exactly what mcp_reader has: no direct access
   to any table, EXECUTE on each mcp procedure the server calls, and no view of the soc schema.

   Azure only. Run it after 01 to 05, signed in with Microsoft Entra as the server's Entra admin: only an Entra
   login can create a user FROM EXTERNAL PROVIDER. sqlcmd fills in $(MCP_APP_IDENTITY) from the environment
   variable of the same name: the name of the App Service, which is its managed identity's name.

   Keep it in step with mcp_reader's rights in 02, 03 and 05: a tool added later gets its GRANT here too.
   When_The_App_Identity_Is_Granted fails if the two users' rights differ. Safe to run again.
   ===================================================================== */

/* Safety check: never create objects in a system database. */
IF DB_NAME() IN (N'master', N'tempdb', N'model', N'msdb')
BEGIN
    RAISERROR(N'You are connected to a system database. Switch to the TradingDemo database first, then run this script again.', 16, 1);
    SET NOEXEC ON;   -- skip everything below
END
GO

/* Safety check: sqlcmd warns about a missing variable but carries on, which would create a user with the literal
   text as its name. ('$' + '(' is split so sqlcmd doesn't replace the pattern itself.) */
IF N'$(MCP_APP_IDENTITY)' = N'' OR N'$(MCP_APP_IDENTITY)' LIKE N'$' + N'(%'
BEGIN
    RAISERROR(N'MCP_APP_IDENTITY is not set. Set the environment variable to the App Service name, then run this script again.', 16, 1);
    SET NOEXEC ON;   -- skip everything below
END
GO

IF USER_ID(N'$(MCP_APP_IDENTITY)') IS NULL
    CREATE USER [$(MCP_APP_IDENTITY)] FROM EXTERNAL PROVIDER;
GO

-- As mcp_reader (02_security.sql): no direct access to any table. The stored procedures are the only way in.
DENY SELECT, INSERT, UPDATE, DELETE, ALTER ON SCHEMA::trading TO [$(MCP_APP_IDENTITY)];

-- As mcp_reader (03_procedures.sql): the procedures the server calls, one by one, never the whole schema.
GRANT EXECUTE ON mcp.GetDatasetInfo      TO [$(MCP_APP_IDENTITY)];
GRANT EXECUTE ON mcp.SearchInstruments   TO [$(MCP_APP_IDENTITY)];
GRANT EXECUTE ON mcp.GetPriceHistory     TO [$(MCP_APP_IDENTITY)];
GRANT EXECUTE ON mcp.GetTopMovers        TO [$(MCP_APP_IDENTITY)];
GRANT EXECUTE ON mcp.FindClients         TO [$(MCP_APP_IDENTITY)];
GRANT EXECUTE ON mcp.GetAccounts         TO [$(MCP_APP_IDENTITY)];
GRANT EXECUTE ON mcp.ListTrades          TO [$(MCP_APP_IDENTITY)];
GRANT EXECUTE ON mcp.GetPositions        TO [$(MCP_APP_IDENTITY)];
GRANT EXECUTE ON mcp.GetClientPositions  TO [$(MCP_APP_IDENTITY)];
GRANT EXECUTE ON mcp.GetPortfolioSummary TO [$(MCP_APP_IDENTITY)];
GRANT EXECUTE ON mcp.SearchKycNotes      TO [$(MCP_APP_IDENTITY)];
GRANT EXECUTE ON mcp.SearchAnalystReports TO [$(MCP_APP_IDENTITY)];
GRANT EXECUTE ON mcp.WriteAudit          TO [$(MCP_APP_IDENTITY)];

-- As mcp_reader (05_soc.sql): the account being watched can't see the watcher.
DENY SELECT ON SCHEMA::soc TO [$(MCP_APP_IDENTITY)];
GO

SET NOEXEC OFF;   -- re-enable execution if a safety check above skipped the script
GO
