/* The least-privilege user the MCP server connects as, and the row-level security that limits which clients
   each caller sees. 03_procedures.sql grants the one thing mcp_reader may do. */

/* Safety check: never create objects in a system database. */
IF DB_NAME() IN (N'master', N'tempdb', N'model', N'msdb')
BEGIN
    RAISERROR(N'You are connected to a system database. Switch to the TradingDemo database first, then run this script again.', 16, 1);
    SET NOEXEC ON;   -- skip everything below
END
GO

/* Safety check: sqlcmd warns about a missing variable but carries on, which would give mcp_reader the
   literal text as its password. ('$' + '(' is split so sqlcmd doesn't replace the pattern itself.) */
IF N'$(MCP_READER_PASSWORD)' LIKE N'$' + N'(%'
BEGIN
    RAISERROR(N'MCP_READER_PASSWORD is not set. Set the environment variable to the mcp_reader password, then run this script again.', 16, 1);
    SET NOEXEC ON;   -- skip everything below
END
GO

-- A contained database user: no server login needed, so this works the same on Azure SQL.
-- sqlcmd fills in $(MCP_READER_PASSWORD) from the environment variable of the same name.
CREATE USER mcp_reader WITH PASSWORD = '$(MCP_READER_PASSWORD)';

-- No direct access to any table. Whatever the server code (or a prompt-injected model) tries,
-- reads and writes fail at the database. The stored procedures in 03 are the only way in.
DENY SELECT, INSERT, UPDATE, DELETE, ALTER ON SCHEMA::trading TO mcp_reader;

-- Client.Email and Account.AccountNumber are masked in 01_schema.sql. mcp_reader has no UNMASK
-- permission, so it only ever sees masked values, e.g. ACCXXXXX678.
GO

/* Row-level security: a trader sees only the clients trading.CallerClient lists for them, with their accounts,
   trades and KYC notes. Compliance sees every client. The MCP server sets the caller's key and role on every
   connection, read-only (SESSION_CONTEXT 'caller_key' and 'role'). The filter applies to every query on these
   tables, so the stored procedures don't need to remember it. A caller with no role, and a trader with no key or
   no rows in CallerClient, sees nothing. db_owner, the admin who loads the data, sees everything. */
CREATE FUNCTION trading.fn_CallerCanSeeClient(@ClientId INT)
RETURNS TABLE
WITH SCHEMABINDING
AS
RETURN
    SELECT 1 AS CanSee
    WHERE  IS_MEMBER(N'db_owner') = 1
       OR  CAST(SESSION_CONTEXT(N'role') AS NVARCHAR(20)) = N'Compliance'
       OR  (CAST(SESSION_CONTEXT(N'role') AS NVARCHAR(20)) = N'Trader'
            AND EXISTS (SELECT 1
                   FROM   trading.CallerClient cc
                   WHERE  cc.ClientId  = @ClientId
                     AND  cc.CallerKey = CAST(SESSION_CONTEXT(N'caller_key') AS NVARCHAR(128))));
GO

CREATE FUNCTION trading.fn_CallerCanSeeAccount(@AccountId INT)
RETURNS TABLE
WITH SCHEMABINDING
AS
RETURN
    SELECT 1 AS CanSee
    WHERE  IS_MEMBER(N'db_owner') = 1
       OR  CAST(SESSION_CONTEXT(N'role') AS NVARCHAR(20)) = N'Compliance'
       OR  (CAST(SESSION_CONTEXT(N'role') AS NVARCHAR(20)) = N'Trader'
            AND EXISTS (SELECT 1
                   FROM   trading.Account a
                   JOIN   trading.CallerClient cc ON cc.ClientId = a.ClientId
                   WHERE  a.AccountId  = @AccountId
                     AND  cc.CallerKey = CAST(SESSION_CONTEXT(N'caller_key') AS NVARCHAR(128))));
GO

CREATE SECURITY POLICY trading.CallerClientFilter
    ADD FILTER PREDICATE trading.fn_CallerCanSeeClient(ClientId)   ON trading.Client,
    ADD FILTER PREDICATE trading.fn_CallerCanSeeClient(ClientId)   ON trading.Account,
    ADD FILTER PREDICATE trading.fn_CallerCanSeeAccount(AccountId) ON trading.Trade,
    ADD FILTER PREDICATE trading.fn_CallerCanSeeClient(ClientId)   ON trading.KycNote
    WITH (STATE = ON);
GO

SET NOEXEC OFF;   -- re-enable execution if the safety check above skipped the script
GO
