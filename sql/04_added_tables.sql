/* =====================================================================
   04_added_tables.sql - tables added after the first release

   Every new table goes here, never in 01_schema.sql, so an existing database gets it without a rebuild:
   `docker compose run --rm db-init` runs this file and 03_procedures.sql again on a database that already exists.
   So everything here must be safe to run twice: create a table only if it's missing, and add its row-level security
   predicate only if it isn't there yet. For example:

   IF OBJECT_ID(N'trading.Example') IS NULL
   BEGIN
       CREATE TABLE trading.Example (...);
   END

   IF NOT EXISTS (SELECT 1 FROM sys.security_predicates WHERE target_object_id = OBJECT_ID(N'trading.Example'))
       ALTER SECURITY POLICY trading.CallerClientFilter
           ADD FILTER PREDICATE trading.fn_CallerCanSeeClient(ClientId) ON trading.Example;

   with a line holding only GO after each of the two parts.

   Procedures reading these tables go in 03_procedures.sql, which runs before this file. That works: SQL Server
   only looks for a procedure's tables when it first runs.
   ===================================================================== */

/* Which clients each read procedure's call returned: one row per client per call, written by the procedure before it
   returns any data, next to its own AuditLog row (Source 'procedure'). So "who looked at this client?" has an answer.
   AuditLog records the call; this records whose data it touched.
   It holds the integer ClientId, never the name. The ledger can't be changed, so a name here would be personal data
   that could never be erased, and the ID stays the same when a name changes. Integer IDs never leave the database,
   and nor does this table: mcp_reader is denied the whole trading schema. An investigator, as db_owner, joins to
   Client for the names.
   No foreign keys, like AuditLog: the record outlives the rows it points at. The data generator's --reset reloads
   the clients with new IDs, so after a reset, old rows here point at different (invented) clients.
   An append-only ledger table, like AuditLog. No row-level security: only db_owner can read it. */
IF OBJECT_ID(N'trading.AuditLogClient') IS NULL
BEGIN
    CREATE TABLE trading.AuditLogClient (
        AuditId  BIGINT NOT NULL,   -- the procedure's row in trading.AuditLog
        ClientId INT    NOT NULL,
        CONSTRAINT PK_AuditLogClient PRIMARY KEY (AuditId, ClientId)
    ) WITH (LEDGER = ON (APPEND_ONLY = ON));
END
GO

/* Analyst reports, searched by meaning. The text comes from the markdown files in DataGenerator/Data/AnalystReports,
   one report per file, loaded by `dotnet run --project DataGenerator -- --embeddings-only`. Each report is split into
   chunks the embedding model can read whole (MarkdownChunker), one row each, and the chunks are what gets searched.
   No client data, so no row-level security. Traders may see published reports only: mcp.SearchAnalystReports decides
   that from the caller's role. */
IF OBJECT_ID(N'trading.AnalystReport') IS NULL
BEGIN
    CREATE TABLE trading.AnalystReport (
        AnalystReportId  INT IDENTITY(1,1) NOT NULL,
        AnalystReportKey UNIQUEIDENTIFIER  NOT NULL CONSTRAINT DF_AnalystReport_Key DEFAULT NEWID(),
        FileName         NVARCHAR(200)     NOT NULL,   -- how the loader knows a file is already loaded
        Title            NVARCHAR(200)     NOT NULL,
        Author           NVARCHAR(100)     NOT NULL,
        ReportDate       DATE              NOT NULL,
        Status           NVARCHAR(10)      NOT NULL,
        Sector           NVARCHAR(50)      NOT NULL,
        CONSTRAINT PK_AnalystReport          PRIMARY KEY (AnalystReportId),
        CONSTRAINT UQ_AnalystReport_Key      UNIQUE (AnalystReportKey),
        CONSTRAINT UQ_AnalystReport_FileName UNIQUE (FileName),
        CONSTRAINT CK_AnalystReport_Status   CHECK (Status IN (N'Draft', N'Published'))
    );
END
GO

/* No vector index on Embedding: with a few dozen chunks, an exact search is instant (see mcp.SearchAnalystReports). */
IF OBJECT_ID(N'trading.AnalystReportChunk') IS NULL
BEGIN
    CREATE TABLE trading.AnalystReportChunk (
        AnalystReportChunkId  INT IDENTITY(1,1) NOT NULL,
        AnalystReportChunkKey UNIQUEIDENTIFIER  NOT NULL CONSTRAINT DF_AnalystReportChunk_Key DEFAULT NEWID(),
        AnalystReportId       INT               NOT NULL,
        ChunkNumber           INT               NOT NULL,   -- from 1, in the order the chunks appear in the report
        Heading               NVARCHAR(200)     NOT NULL,
        ChunkText             NVARCHAR(MAX)     NOT NULL,   -- starts with "Title > Heading"; this is what gets embedded
        Embedding             VECTOR(384)       NULL,
        CONSTRAINT PK_AnalystReportChunk        PRIMARY KEY (AnalystReportChunkId),
        CONSTRAINT UQ_AnalystReportChunk_Key    UNIQUE (AnalystReportChunkKey),
        CONSTRAINT UQ_AnalystReportChunk_Number UNIQUE (AnalystReportId, ChunkNumber),
        CONSTRAINT FK_AnalystReportChunk_AnalystReport FOREIGN KEY (AnalystReportId) REFERENCES trading.AnalystReport (AnalystReportId)
    );
    CREATE INDEX IX_AnalystReportChunk_AnalystReportId ON trading.AnalystReportChunk (AnalystReportId);
END
GO
