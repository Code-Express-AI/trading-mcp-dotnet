/* =====================================================================
   05_soc.sql - what the security operations center (SOC) can see

   A separate schema, soc, and a separate database user, soc_reader, for the monitoring tool (Grafana locally).
   Named for the job, not the product, so it stays right if the tool changes.

   - Least privilege: soc_reader can SELECT the views and functions in soc, and nothing else. It can't read the
     audit tables themselves, run the mcp procedures, or write anything. It sees the columns soc chooses: never
     a tool's arguments, which can hold what someone typed, and never a client ID.
   - Separation of duties: the watcher can't change the record, and the account being watched (mcp_reader) can't
     see the watcher.

   The soc objects read trading tables that soc_reader is denied, through ownership chaining, as the mcp procedures
   do: both schemas are owned by dbo.

   Safe to run again: db-init runs it, with 03 and 04, on a database that already exists. soc_reader is optional:
   with no SOC_READER_PASSWORD, the views are created but the user isn't.
   ===================================================================== */

/* Safety check: never create objects in a system database. */
IF DB_NAME() IN (N'master', N'tempdb', N'model', N'msdb')
BEGIN
    RAISERROR(N'You are connected to a system database. Switch to the TradingDemo database first, then run this script again.', 16, 1);
    SET NOEXEC ON;   -- skip everything below
END
GO

-- CREATE SCHEMA has to be the only statement in its batch, hence EXEC.
IF SCHEMA_ID(N'soc') IS NULL
    EXEC(N'CREATE SCHEMA soc');
GO

/* Every tool call the server recorded, without its arguments. */
CREATE OR ALTER VIEW soc.ToolCalls AS
SELECT  OccurredAtUtc, Caller, CallerKey, Role, Host, ToolName, RowsReturned, DurationMs, Success, Error, RequestId
FROM    trading.AuditLog
WHERE   Source = N'server';
GO

/* How many different clients each caller read between two times (UTC), from the clients the procedures recorded
   (trading.AuditLogClient). The alert rule uses it: a caller suddenly reading across many clients is what an
   insider sweep looks like, where a count of calls would go off on every busy morning.
   A function rather than a view, so the count is over the whole window: per-minute counts can't be added up into
   distinct clients without handing out client IDs. */
CREATE OR ALTER FUNCTION soc.ClientsReadPerCaller (@FromUtc DATETIME2(3), @ToUtc DATETIME2(3))
RETURNS TABLE
AS
RETURN
    SELECT  a.CallerKey,
            MAX(a.Caller)               AS Caller,
            COUNT(DISTINCT ac.ClientId) AS ClientsRead,
            COUNT(DISTINCT a.AuditId)   AS Calls
    FROM    trading.AuditLog a
    JOIN    trading.AuditLogClient ac ON ac.AuditId = a.AuditId
    WHERE   a.Source = N'procedure'
      AND   a.OccurredAtUtc >= @FromUtc
      AND   a.OccurredAtUtc <  @ToUtc
    GROUP BY a.CallerKey;
GO

/* The user, created or given the current password. sqlcmd fills in $(SOC_READER_PASSWORD) from the environment
   variable of the same name. Empty or missing: no user. ('$' + '(' is split so sqlcmd doesn't replace the pattern
   itself.) */
IF N'$(SOC_READER_PASSWORD)' = N'' OR N'$(SOC_READER_PASSWORD)' LIKE N'$' + N'(%'
    PRINT N'SOC_READER_PASSWORD is not set, so the soc_reader user was not created. Grafana needs it for the alert rule.';
ELSE IF USER_ID(N'soc_reader') IS NULL
    CREATE USER soc_reader WITH PASSWORD = '$(SOC_READER_PASSWORD)';
ELSE
    ALTER USER soc_reader WITH PASSWORD = '$(SOC_READER_PASSWORD)';
GO

/* soc_reader may read the two soc objects below and do nothing else. A DENY beats any GRANT, so:
   - Denied across the whole database: writing, running, changing or creating anything, and reading how anything is
     built. That covers objects added later too.
   - SELECT can't be denied database-wide, or it would block the soc objects as well, so it's denied on every other
     schema instead. Add a line here for any new schema. */
IF USER_ID(N'soc_reader') IS NOT NULL
BEGIN
    DENY INSERT, UPDATE, DELETE, EXECUTE, ALTER, REFERENCES, VIEW DEFINITION TO soc_reader;
    DENY SELECT ON SCHEMA::trading TO soc_reader;
    DENY SELECT ON SCHEMA::mcp     TO soc_reader;
    DENY SELECT ON SCHEMA::dbo     TO soc_reader;
    GRANT SELECT ON soc.ToolCalls            TO soc_reader;
    GRANT SELECT ON soc.ClientsReadPerCaller TO soc_reader;
END
GO

-- The account being watched can't see the watcher.
IF USER_ID(N'mcp_reader') IS NOT NULL
    DENY SELECT ON SCHEMA::soc TO mcp_reader;
GO

SET NOEXEC OFF;   -- re-enable execution if the safety check above skipped the script
GO
