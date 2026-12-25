/* The stored procedures: the only thing the MCP server can run. Safe to run again after changes.

   Why this works: the mcp and trading schemas are both owned by dbo, so SQL Server's "ownership chaining"
   lets a procedure read tables its caller can't touch. Each procedure is a hard cap on what the model can
   ask for: fixed columns, row limits, no free-form SQL. Dynamic SQL (EXEC(@sql)) breaks the chain, so
   don't use it in these procedures.

   Errors numbered 50000+ (THROW) are argument problems only the database can spot, such as an unknown
   ticker. The MCP server passes their messages straight to the model, so write them for it. */

/* Safety check: never create objects in a system database. */
IF DB_NAME() IN (N'master', N'tempdb', N'model', N'msdb')
BEGIN
    RAISERROR(N'You are connected to a system database. Switch to the TradingDemo database first, then run this script again.', 16, 1);
    SET NOEXEC ON;   -- skip everything below
END
GO

-- CREATE SCHEMA has to be the only statement in its batch, hence EXEC.
IF SCHEMA_ID(N'mcp') IS NULL
    EXEC(N'CREATE SCHEMA mcp');
GO

-- A database created before AuditLog had a Role column gets it here, not in 04, because the procedures below need it.
IF COL_LENGTH(N'trading.AuditLog', N'Role') IS NULL
    ALTER TABLE trading.AuditLog ADD Role NVARCHAR(20) NULL;
GO

/* Every read procedure calls this first, so the database records each call itself, whoever runs it.
   It closes two gaps:
   - Inside the caller's transaction, a ROLLBACK after the rows come back would remove the record.
     So calls inside a transaction are refused. (The MCP server never opens one.)
   - Written after the SELECT, the record would be lost if a client disconnected once it had the rows.
     So it's written first, and commits on its own.
   It writes Source 'procedure'. mcp.WriteAudit can only write Source 'server', so mcp_reader can't forge a
   procedure's row. This helper lives in the trading schema, so mcp_reader can't run it directly; the mcp
   procedures reach it, and the table, through ownership chaining.
   @AuditId returns the new row's ID, for a procedure that returns client data to record whose (trading.AuditLogClient).
   Such a procedure also sets IMPLICIT_TRANSACTIONS OFF itself: the SET here ends with this procedure, and its own
   INSERT into AuditLogClient must commit on its own too. */
CREATE OR ALTER PROCEDURE trading.RecordProcedureCall
    @ProcedureName NVARCHAR(128),
    @Arguments     NVARCHAR(4000),
    @AuditId       BIGINT = NULL OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET IMPLICIT_TRANSACTIONS OFF;
    IF @@TRANCOUNT > 0
        THROW 50009, N'This procedure can''t run inside a transaction.', 1;
    INSERT trading.AuditLog (Source, DatabaseUser, Caller, CallerKey, Role, RequestId, ToolName, Parameters)
    VALUES (N'procedure',
            USER_NAME(),
            CAST(SESSION_CONTEXT(N'caller') AS NVARCHAR(200)),
            CAST(SESSION_CONTEXT(N'caller_key') AS NVARCHAR(128)),
            CAST(SESSION_CONTEXT(N'role') AS NVARCHAR(20)),
            CAST(SESSION_CONTEXT(N'request_id') AS CHAR(32)),
            @ProcedureName, @Arguments);
    SET @AuditId = SCOPE_IDENTITY();
END
GO

CREATE OR ALTER PROCEDURE mcp.GetDatasetInfo
AS
BEGIN
    SET NOCOUNT ON;
    EXEC trading.RecordProcedureCall N'mcp.GetDatasetInfo', NULL;
    SELECT  (SELECT MIN(PriceDate) FROM trading.InstrumentPrice) AS FirstPriceDate,
            (SELECT MAX(PriceDate) FROM trading.InstrumentPrice) AS LastPriceDate,
            (SELECT COUNT(*) FROM trading.Instrument)            AS Instruments,
            (SELECT COUNT(*) FROM trading.Account)               AS Accounts,
            (SELECT COUNT(*) FROM trading.Trade)                 AS Trades;
END
GO

CREATE OR ALTER PROCEDURE mcp.SearchInstruments
    @Text NVARCHAR(100)
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Arguments NVARCHAR(4000) = (SELECT @Text AS [text] FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    EXEC trading.RecordProcedureCall N'mcp.SearchInstruments', @Arguments;
    SET @Text = LTRIM(RTRIM(@Text));
    IF LEN(@Text) < 1 RETURN;

    /* Escape LIKE wildcards so '%' or '_' match literally instead of matching everything. */
    DECLARE @Pattern NVARCHAR(300) = REPLACE(REPLACE(REPLACE(@Text, '[', '[[]'), '%', '[%]'), '_', '[_]');

    SELECT TOP (25) Ticker, Name, Sector, Currency
    FROM   trading.Instrument
    WHERE  Ticker LIKE @Pattern + '%' OR Name LIKE '%' + @Pattern + '%'
    ORDER BY Ticker;
END
GO

/* Most recent 250 bars inside the requested range, returned oldest-first. */
CREATE OR ALTER PROCEDURE mcp.GetPriceHistory
    @Ticker NVARCHAR(10),
    @From   DATE = NULL,
    @To     DATE = NULL
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Arguments NVARCHAR(4000) = (SELECT @Ticker AS ticker, @From AS [from], @To AS [to] FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    EXEC trading.RecordProcedureCall N'mcp.GetPriceHistory', @Arguments;
    SET @From = ISNULL(@From, '1900-01-01');
    SET @To   = ISNULL(@To,   '9999-12-31');
    IF NOT EXISTS (SELECT 1 FROM trading.Instrument WHERE Ticker = @Ticker)
        THROW 50001, N'Unknown ticker. Use search_instruments to find the right one.', 1;

    WITH recent AS (
        SELECT TOP (250) p.PriceDate, p.OpenPrice, p.HighPrice, p.LowPrice, p.ClosePrice, p.Volume
        FROM   trading.InstrumentPrice p
        JOIN   trading.Instrument i ON i.InstrumentId = p.InstrumentId
        WHERE  i.Ticker = @Ticker
          AND  p.PriceDate BETWEEN @From AND @To
        ORDER BY p.PriceDate DESC
    )
    SELECT PriceDate,
           OpenPrice  AS [Open],
           HighPrice  AS [High],
           LowPrice   AS [Low],
           ClosePrice AS [Close],
           Volume
    FROM   recent
    ORDER BY PriceDate;
END
GO

/* Daily % change vs the previous trading day. @Date snaps back to the last trading day on/before it. */
CREATE OR ALTER PROCEDURE mcp.GetTopMovers
    @Date  DATE = NULL,
    @Count INT  = 5
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Arguments NVARCHAR(4000) = (SELECT @Date AS [date], @Count AS [count] FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    EXEC trading.RecordProcedureCall N'mcp.GetTopMovers', @Arguments;
    IF @Count < 1  SET @Count = 1;
    IF @Count > 20 SET @Count = 20;

    SET @Date = (SELECT MAX(PriceDate) FROM trading.InstrumentPrice WHERE PriceDate <= ISNULL(@Date, '9999-12-31'));
    IF @Date IS NULL
        THROW 50003, N'No prices on or before this date. Call get_dataset_info for the available range.', 1;

    WITH w AS (
        SELECT p.InstrumentId, p.PriceDate, p.ClosePrice,
               LAG(p.ClosePrice) OVER (PARTITION BY p.InstrumentId ORDER BY p.PriceDate) AS PrevClose
        FROM   trading.InstrumentPrice p
        WHERE  p.PriceDate BETWEEN DATEADD(DAY, -7, @Date) AND @Date
    )
    SELECT TOP (@Count)
           i.Ticker, i.Name, w.PriceDate, w.ClosePrice, w.PrevClose,
           ROUND((w.ClosePrice / w.PrevClose - 1) * 100, 2) AS ChangePct
    FROM   w
    JOIN   trading.Instrument i ON i.InstrumentId = w.InstrumentId
    WHERE  w.PriceDate = @Date AND w.PrevClose IS NOT NULL
    ORDER BY ABS(w.ClosePrice / w.PrevClose - 1) DESC;
END
GO

/* Replaced by mcp.FindClients and mcp.GetAccounts. Dropping it removes its grant too, so on a database made
   before the change the old procedure can't still be run. */
DROP PROCEDURE IF EXISTS mcp.FindAccounts;
GO

/* Search by part of the client's name, by their exact country, or both. Returns each client's ClientKey, which
   get_accounts takes: names are for finding, keys are for acting, because two clients can share a name. */
CREATE OR ALTER PROCEDURE mcp.FindClients
    @Name    NVARCHAR(100) = NULL,
    @Country NVARCHAR(50)  = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET IMPLICIT_TRANSACTIONS OFF;   -- so the AuditLogClient rows commit on their own
    DECLARE @Arguments NVARCHAR(4000) = (SELECT @Name AS [name], @Country AS country FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    DECLARE @AuditId BIGINT;
    EXEC trading.RecordProcedureCall N'mcp.FindClients', @Arguments, @AuditId OUTPUT;
    SET @Name = NULLIF(LTRIM(RTRIM(@Name)), N'');
    SET @Country = NULLIF(LTRIM(RTRIM(@Country)), N'');
    IF @Name IS NULL AND @Country IS NULL RETURN;
    IF LEN(@Name) < 2 RETURN;

    /* Checked against the clients the caller can see (row-level security), so a country with only hidden clients
       gets the same message as one with no clients at all. */
    IF @Country IS NOT NULL AND NOT EXISTS (SELECT 1 FROM trading.Client WHERE Country = @Country)
        THROW 50005, N'No clients in that country. Use the country''s full English name, for example ''United Kingdom''.', 1;

    /* Escape LIKE wildcards, otherwise '%%' passes the 2-character minimum and matches every client.
       Characters the collation ignores, such as two byte-order marks, would do the same; the server refuses them. */
    DECLARE @Pattern NVARCHAR(300) = REPLACE(REPLACE(REPLACE(@Name, '[', '[[]'), '%', '[%]'), '_', '[_]');

    /* Find the clients first, so they're recorded before any row goes back. */
    DECLARE @Found TABLE (ClientId INT PRIMARY KEY);
    INSERT @Found (ClientId)
    SELECT TOP (25) c.ClientId
    FROM   trading.Client c
    WHERE  (@Name IS NULL OR c.FullName LIKE '%' + @Pattern + '%')
      AND  (@Country IS NULL OR c.Country = @Country)
    ORDER BY c.FullName, c.ClientId;

    INSERT trading.AuditLogClient (AuditId, ClientId) SELECT @AuditId, ClientId FROM @Found;

    SELECT c.ClientKey, c.FullName AS ClientName, c.Country, c.RiskProfile,
           (SELECT COUNT(*) FROM trading.Account a WHERE a.ClientId = c.ClientId) AS Accounts
    FROM   @Found f
    JOIN   trading.Client c ON c.ClientId = f.ClientId
    ORDER BY c.FullName, c.ClientId;
END
GO

/* One client's accounts. AccountNumber comes back MASKED (Dynamic Data Masking), so the agent works with
   AccountKey instead. */
CREATE OR ALTER PROCEDURE mcp.GetAccounts
    @ClientKey UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SET IMPLICIT_TRANSACTIONS OFF;   -- so the AuditLogClient row commits on its own
    DECLARE @Arguments NVARCHAR(4000) = (SELECT @ClientKey AS clientKey FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    DECLARE @AuditId BIGINT;
    EXEC trading.RecordProcedureCall N'mcp.GetAccounts', @Arguments, @AuditId OUTPUT;

    /* Row-level security hides other traders' clients, so a hidden client gets the same message as a missing one. */
    DECLARE @ClientId INT;
    SELECT @ClientId = ClientId FROM trading.Client WHERE ClientKey = @ClientKey;
    IF @ClientId IS NULL
        THROW 50007, N'Unknown clientKey. Use find_clients to look it up.', 1;

    /* The client, recorded whether or not they have accounts: the caller asked about this client. */
    INSERT trading.AuditLogClient (AuditId, ClientId) VALUES (@AuditId, @ClientId);

    SELECT TOP (25) a.AccountKey, a.AccountNumber, c.FullName AS ClientName, a.AccountType, a.BaseCurrency, a.OpenedOn
    FROM   trading.Account a
    JOIN   trading.Client  c ON c.ClientId = a.ClientId
    WHERE  a.ClientId = @ClientId
    ORDER BY a.AccountId;
END
GO

CREATE OR ALTER PROCEDURE mcp.ListTrades
    @AccountKey UNIQUEIDENTIFIER,
    @From       DATE = NULL,
    @To         DATE = NULL,
    @Ticker     NVARCHAR(10) = NULL,
    @Page       INT = 1
AS
BEGIN
    SET NOCOUNT ON;
    SET IMPLICIT_TRANSACTIONS OFF;   -- so the AuditLogClient row commits on its own
    DECLARE @Arguments NVARCHAR(4000) = (SELECT @AccountKey AS accountKey, @From AS [from], @To AS [to], @Ticker AS ticker, @Page AS page FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    DECLARE @AuditId BIGINT;
    EXEC trading.RecordProcedureCall N'mcp.ListTrades', @Arguments, @AuditId OUTPUT;
    DECLARE @PageSize INT = 50;
    IF @Page < 1    SET @Page = 1;
    IF @Page > 1000 SET @Page = 1000;
    DECLARE @AccountId INT, @ClientId INT;
    SELECT @AccountId = AccountId, @ClientId = ClientId FROM trading.Account WHERE AccountKey = @AccountKey;
    IF @AccountId IS NULL
        THROW 50002, N'Unknown accountKey. Use get_accounts to look it up.', 1;
    IF @Ticker IS NOT NULL AND NOT EXISTS (SELECT 1 FROM trading.Instrument WHERE Ticker = @Ticker)
        THROW 50001, N'Unknown ticker. Use search_instruments to find the right one.', 1;
    /* The account's client, recorded whether or not it has rows: the caller asked about this client. */
    INSERT trading.AuditLogClient (AuditId, ClientId) VALUES (@AuditId, @ClientId);

    SELECT t.TradeTimestamp, i.Ticker, RTRIM(t.Side) AS Side,
           t.Quantity, t.Price, t.Fees, t.Status
    FROM   trading.Trade t
    JOIN   trading.Instrument i ON i.InstrumentId = t.InstrumentId
    WHERE  t.AccountId = @AccountId
      AND (@From   IS NULL OR t.TradeTimestamp >= @From)
      AND (@To     IS NULL OR t.TradeTimestamp <  DATEADD(DAY, 1, @To))
      AND (@Ticker IS NULL OR i.Ticker = @Ticker)
    ORDER BY t.TradeTimestamp DESC, t.TradeId DESC
    OFFSET (@Page - 1) * @PageSize ROWS FETCH NEXT @PageSize ROWS ONLY;
END
GO

CREATE OR ALTER PROCEDURE mcp.GetPositions
    @AccountKey UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SET IMPLICIT_TRANSACTIONS OFF;   -- so the AuditLogClient row commits on its own
    DECLARE @Arguments NVARCHAR(4000) = (SELECT @AccountKey AS accountKey FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    DECLARE @AuditId BIGINT;
    EXEC trading.RecordProcedureCall N'mcp.GetPositions', @Arguments, @AuditId OUTPUT;
    DECLARE @AccountId INT, @ClientId INT;
    SELECT @AccountId = AccountId, @ClientId = ClientId FROM trading.Account WHERE AccountKey = @AccountKey;
    IF @AccountId IS NULL
        THROW 50002, N'Unknown accountKey. Use get_accounts to look it up.', 1;
    /* The account's client, recorded whether or not it has rows: the caller asked about this client. */
    INSERT trading.AuditLogClient (AuditId, ClientId) VALUES (@AuditId, @ClientId);
    SELECT TOP (200)
           Ticker, InstrumentName, Sector, Currency,
           NetQuantity, AvgBuyPrice, PriceAsOf, LastPrice, MarketValue, UnrealisedPnL,
           CAST(CASE WHEN AvgBuyPrice > 0 THEN (LastPrice / AvgBuyPrice - 1) * 100 END AS DECIMAL(9,2)) AS UnrealisedPnLPct
    FROM   trading.v_PositionValuation
    WHERE  AccountId = @AccountId
    ORDER BY MarketValue DESC;
END
GO

/* Every holding in every account of one client, in one call: the same as get_accounts, then get_positions for
   each account. AccountKey comes back so the model can go on to list_trades or get_portfolio_summary. */
CREATE OR ALTER PROCEDURE mcp.GetClientPositions
    @ClientKey UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SET IMPLICIT_TRANSACTIONS OFF;   -- so the AuditLogClient row commits on its own
    DECLARE @Arguments NVARCHAR(4000) = (SELECT @ClientKey AS clientKey FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    DECLARE @AuditId BIGINT;
    EXEC trading.RecordProcedureCall N'mcp.GetClientPositions', @Arguments, @AuditId OUTPUT;

    /* Row-level security hides other traders' clients, so a hidden client gets the same message as a missing one. */
    DECLARE @ClientId INT;
    SELECT @ClientId = ClientId FROM trading.Client WHERE ClientKey = @ClientKey;
    IF @ClientId IS NULL
        THROW 50007, N'Unknown clientKey. Use find_clients to look it up.', 1;

    /* The client, recorded whether or not they hold anything: the caller asked about this client. */
    INSERT trading.AuditLogClient (AuditId, ClientId) VALUES (@AuditId, @ClientId);

    SELECT TOP (500)
           a.AccountKey, a.AccountType, a.BaseCurrency,
           p.Ticker, p.InstrumentName, p.Sector, p.Currency,
           p.NetQuantity, p.AvgBuyPrice, p.PriceAsOf, p.LastPrice, p.MarketValue, p.UnrealisedPnL,
           CAST(CASE WHEN p.AvgBuyPrice > 0 THEN (p.LastPrice / p.AvgBuyPrice - 1) * 100 END AS DECIMAL(9,2)) AS UnrealisedPnLPct
    FROM   trading.v_PositionValuation p
    JOIN   trading.Account a ON a.AccountId = p.AccountId
    WHERE  a.ClientId = @ClientId
    ORDER BY a.AccountId, p.MarketValue DESC;
END
GO

/* One row per sector plus a TOTAL row. */
CREATE OR ALTER PROCEDURE mcp.GetPortfolioSummary
    @AccountKey UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SET IMPLICIT_TRANSACTIONS OFF;   -- so the AuditLogClient row commits on its own
    DECLARE @Arguments NVARCHAR(4000) = (SELECT @AccountKey AS accountKey FOR JSON PATH, WITHOUT_ARRAY_WRAPPER);
    DECLARE @AuditId BIGINT;
    EXEC trading.RecordProcedureCall N'mcp.GetPortfolioSummary', @Arguments, @AuditId OUTPUT;
    DECLARE @AccountId INT, @ClientId INT;
    SELECT @AccountId = AccountId, @ClientId = ClientId FROM trading.Account WHERE AccountKey = @AccountKey;
    IF @AccountId IS NULL
        THROW 50002, N'Unknown accountKey. Use get_accounts to look it up.', 1;
    /* The account's client, recorded whether or not it has rows: the caller asked about this client. */
    INSERT trading.AuditLogClient (AuditId, ClientId) VALUES (@AuditId, @ClientId);
    SELECT CASE WHEN GROUPING(Sector) = 1 THEN 'TOTAL' ELSE Sector END AS Sector,
           MAX(Currency)        AS Currency,
           COUNT(*)             AS Positions,
           SUM(MarketValue)     AS MarketValue,
           SUM(UnrealisedPnL)   AS UnrealisedPnL
    FROM   trading.v_PositionValuation
    WHERE  AccountId = @AccountId
    GROUP BY ROLLUP(Sector)
    HAVING COUNT(*) > 0
    ORDER BY GROUPING(Sector), SUM(MarketValue) DESC;
END
GO

/* KYC notes closest in meaning to a question. The server turns the question into 384 numbers with the same model
   that embedded the notes, and passes them here as a JSON array; the question itself never reaches the database.
   Exact search, with no vector index: VECTOR_DISTANCE over every note the caller may see. The data is tiny, so an
   index buys nothing, and an approximate index can apply row-level security after it finds its nearest matches,
   and return fewer rows than asked. Row-level security on KycNote decides whose notes come back.
   Note comes back as written; the server redacts personal details before the model sees it. */
CREATE OR ALTER PROCEDURE mcp.SearchKycNotes
    @Embedding  NVARCHAR(MAX),
    @ClientName NVARCHAR(100) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET IMPLICIT_TRANSACTIONS OFF;   -- so the AuditLogClient rows commit on their own
    DECLARE @Arguments NVARCHAR(4000) = (SELECT @ClientName AS clientName FOR JSON PATH, INCLUDE_NULL_VALUES, WITHOUT_ARRAY_WRAPPER);
    DECLARE @AuditId BIGINT;
    EXEC trading.RecordProcedureCall N'mcp.SearchKycNotes', @Arguments, @AuditId OUTPUT;
    /* The server hides this tool from traders. This refuses one that reaches the procedure some other way. */
    IF CAST(SESSION_CONTEXT(N'role') AS NVARCHAR(20)) IS DISTINCT FROM N'Compliance'
        THROW 50006, N'Only compliance can search KYC notes.', 1;
    DECLARE @Vector VECTOR(384) = CAST(@Embedding AS VECTOR(384));
    /* Only notes the caller may see count, so a caller with no access gets no rows, not this message. */
    IF EXISTS (SELECT 1 FROM trading.KycNote WHERE Embedding IS NULL)
        THROW 50004, N'Some KYC notes can''t be searched yet: they have no embeddings. Ask the user to run: dotnet run --project DataGenerator -- --embeddings-only', 1;

    /* Escape LIKE wildcards so '%' or '_' match literally instead of matching every client. */
    DECLARE @Pattern NVARCHAR(300) = REPLACE(REPLACE(REPLACE(NULLIF(LTRIM(RTRIM(@ClientName)), N''), '[', '[[]'), '%', '[%]'), '_', '[_]');

    /* Find the notes first, so their clients are recorded before any row goes back. */
    DECLARE @Found TABLE (KycNoteId INT PRIMARY KEY, ClientId INT NOT NULL, Distance FLOAT NOT NULL);
    INSERT @Found (KycNoteId, ClientId, Distance)
    SELECT TOP (10) n.KycNoteId, n.ClientId, VECTOR_DISTANCE('cosine', n.Embedding, @Vector)
    FROM   trading.KycNote n
    JOIN   trading.Client  c ON c.ClientId = n.ClientId
    WHERE  n.Embedding IS NOT NULL
      AND (@Pattern IS NULL OR c.FullName LIKE '%' + @Pattern + '%')
    ORDER BY VECTOR_DISTANCE('cosine', n.Embedding, @Vector), n.KycNoteId;

    INSERT trading.AuditLogClient (AuditId, ClientId) SELECT DISTINCT @AuditId, ClientId FROM @Found;

    SELECT c.FullName AS ClientName, n.NoteDate, n.Author, n.Note,
           CAST(1 - f.Distance AS DECIMAL(4,3)) AS Similarity
    FROM   @Found f
    JOIN   trading.KycNote n ON n.KycNoteId = f.KycNoteId
    JOIN   trading.Client  c ON c.ClientId = f.ClientId
    ORDER BY f.Distance, f.KycNoteId;
END
GO

/* Analyst report chunks closest in meaning to a question, with their report's title, author, date, status and sector.
   The server turns the question into 384 numbers with the same model that embedded the chunks, and passes them here
   as a JSON array; the question itself never reaches the database.
   Exact search, with no vector index: VECTOR_DISTANCE over every chunk the caller may see. The data is tiny, so an
   index buys nothing, and an approximate index can apply a filter after it finds its nearest matches, and return
   fewer rows than asked.
   Traders see published reports only: an unpublished report must not reach a trader before it's published (the
   information barrier). Compliance sees drafts too. Decided here, from the role in the session context, so no
   caller can get round it. No client data, so nothing goes in AuditLogClient. */
CREATE OR ALTER PROCEDURE mcp.SearchAnalystReports
    @Embedding NVARCHAR(MAX)
AS
BEGIN
    SET NOCOUNT ON;
    EXEC trading.RecordProcedureCall N'mcp.SearchAnalystReports', NULL;
    DECLARE @Vector VECTOR(384) = CAST(@Embedding AS VECTOR(384));
    DECLARE @SeesDrafts BIT =
        CASE WHEN CAST(SESSION_CONTEXT(N'role') AS NVARCHAR(20)) = N'Compliance' THEN 1 ELSE 0 END;

    /* Only chunks the caller may see count, so a trader learns nothing about drafts from this message. */
    IF NOT EXISTS (SELECT 1 FROM trading.AnalystReportChunk k JOIN trading.AnalystReport r ON r.AnalystReportId = k.AnalystReportId
                   WHERE r.Status = N'Published' OR @SeesDrafts = 1)
       OR EXISTS (SELECT 1 FROM trading.AnalystReportChunk k JOIN trading.AnalystReport r ON r.AnalystReportId = k.AnalystReportId
                  WHERE k.Embedding IS NULL AND (r.Status = N'Published' OR @SeesDrafts = 1))
        THROW 50010, N'The analyst reports can''t be searched yet: they aren''t loaded, or have no embeddings. Ask the user to run: dotnet run --project DataGenerator -- --embeddings-only', 1;

    SELECT TOP (10)
           r.Title, r.Author, r.ReportDate, r.Status, r.Sector, k.ChunkText AS Text,
           CAST(1 - VECTOR_DISTANCE('cosine', k.Embedding, @Vector) AS DECIMAL(4,3)) AS Similarity
    FROM   trading.AnalystReportChunk k
    JOIN   trading.AnalystReport      r ON r.AnalystReportId = k.AnalystReportId
    WHERE  r.Status = N'Published' OR @SeesDrafts = 1
    ORDER BY VECTOR_DISTANCE('cosine', k.Embedding, @Vector), k.AnalystReportChunkId;
END
GO

/* The only write mcp_reader can make. It can add the server's audit rows (Source 'server') but never read or
   change them, and never write a procedure's row. */
CREATE OR ALTER PROCEDURE mcp.WriteAudit
    @Caller       NVARCHAR(200),
    @ToolName     NVARCHAR(100),
    @Parameters   NVARCHAR(MAX),
    @RowsReturned INT = NULL,
    @DurationMs   INT = NULL,
    @Success      BIT,
    @Error        NVARCHAR(500) = NULL,
    @Host         NVARCHAR(200) = NULL,
    @ToolCallId   NVARCHAR(100) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    INSERT trading.AuditLog (Source, DatabaseUser, CallerKey, Role, RequestId, Caller, ToolName, Parameters,
                             RowsReturned, DurationMs, Success, Error, Host, ToolCallId)
    VALUES (N'server', USER_NAME(), CAST(SESSION_CONTEXT(N'caller_key') AS NVARCHAR(128)),
            CAST(SESSION_CONTEXT(N'role') AS NVARCHAR(20)),
            CAST(SESSION_CONTEXT(N'request_id') AS CHAR(32)),
            @Caller, @ToolName, @Parameters, @RowsReturned, @DurationMs, @Success, @Error, @Host, @ToolCallId);
END
GO

-- mcp_reader may run these procedures and nothing else. A procedure that isn't listed here can't be
-- run by the MCP server, so add a line only for a procedure the server calls.
GRANT EXECUTE ON mcp.GetDatasetInfo      TO mcp_reader;
GRANT EXECUTE ON mcp.SearchInstruments   TO mcp_reader;
GRANT EXECUTE ON mcp.GetPriceHistory     TO mcp_reader;
GRANT EXECUTE ON mcp.GetTopMovers        TO mcp_reader;
GRANT EXECUTE ON mcp.FindClients         TO mcp_reader;
GRANT EXECUTE ON mcp.GetAccounts         TO mcp_reader;
GRANT EXECUTE ON mcp.ListTrades          TO mcp_reader;
GRANT EXECUTE ON mcp.GetPositions        TO mcp_reader;
GRANT EXECUTE ON mcp.GetClientPositions  TO mcp_reader;
GRANT EXECUTE ON mcp.GetPortfolioSummary TO mcp_reader;
GRANT EXECUTE ON mcp.SearchKycNotes      TO mcp_reader;
GRANT EXECUTE ON mcp.SearchAnalystReports TO mcp_reader;
GRANT EXECUTE ON mcp.WriteAudit          TO mcp_reader;
GO

SET NOEXEC OFF;   -- re-enable execution if the safety check above skipped the script
GO
