using System.Text.Json;
using Microsoft.Data.SqlClient;
using TradingDataGenerator;
using TradingDataGenerator.Database;
using TradingDataGenerator.Generation;
using TradingMcp.Repository;
using TradingMcp.Tools;

namespace XTests.Integration;

// Row-level security, end to end: the real scripts and data loader in a throwaway database, queried as mcp_reader
// through the repository, exactly as the server does. With 10 clients, the trader "copilot" sees clients 1, 5 and 9
// plus the shared 4 and 8, the trader "claude" sees 2, 6 and 10 plus the shared ones, and "local" and "compliance",
// which have the Compliance role, see all of them.
[Trait("Category", "Integration")]
public class When_Rows_Are_Filtered_By_Caller : IAsyncLifetime
{
    private readonly string _database = $"TradingDemoTest_{Guid.NewGuid():N}";
    private bool _created;

    public async ValueTask InitializeAsync()
    {
        if (IntegrationDatabase.SkipReason is not null)
        {
            return;
        }

        await IntegrationDatabase.ExecuteAsync(
            $"CREATE DATABASE [{_database}]; ALTER DATABASE [{_database}] SET CONTAINMENT = PARTIAL;",
            IntegrationDatabase.AdminConnectionString("master"));
        _created = true;

        var admin = IntegrationDatabase.AdminConnectionString(_database);
        await IntegrationDatabase.RunScriptAsync("01_schema.sql", admin);
        await IntegrationDatabase.RunScriptAsync("02_security.sql", admin,
            script => script.Replace("$(MCP_READER_PASSWORD)", IntegrationDatabase.ReaderPassword));
        await IntegrationDatabase.RunScriptAsync("03_procedures.sql", admin);
        await IntegrationDatabase.RunScriptAsync("04_added_tables.sql", admin);

        var options = GeneratorOptions.Parse(
            ["--seed=42", "--years=1", "--instruments=5", "--clients=10", "--trades-per-account=5", "--end-date=2025-12-31"],
            "Server=unused;Database=unused", new DateTime(2026, 3, 15), Path.GetTempPath());
        await new DatabaseSeeder(admin).SeedAsync(SyntheticData.Generate(options), clearExistingData: false);
    }

    public async ValueTask DisposeAsync()
    {
        if (!_created)
        {
            return;
        }

        SqlConnection.ClearAllPools();
        await IntegrationDatabase.ExecuteAsync(
            $"ALTER DATABASE [{_database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_database}];",
            IntegrationDatabase.AdminConnectionString("master"));
    }

    private TradingRepository RepositoryFor(string? tokenName, string? role = null) =>
        IntegrationDatabase.RepositoryFor(tokenName, IntegrationDatabase.ReaderConnectionStringFor(_database), role);

    // Looked up as sa (db_owner), which row-level security doesn't filter.
    private Task<T> AsAdminAsync<T>(string sql) => IntegrationDatabase.QueryScalarAsync<T>(sql, _database);

    private Task<int> CountAsAdminAsync(string table, string where = "1 = 1") =>
        AsAdminAsync<int>($"SELECT COUNT(*) FROM {table} t WHERE {where}");

    // The same rule as CallerClientGenerator: copilot's quarter, the shared quarter, and every Thompson.
    private const string CopilotsClientIds =
        "SELECT ClientId FROM trading.Client WHERE ClientId % 4 IN (0, 1) OR FullName LIKE N'% Thompson'";
    private const string CopilotsAccounts = $"t.ClientId IN ({CopilotsClientIds})";
    private const string CopilotsTrades = $"t.AccountId IN (SELECT AccountId FROM trading.Account WHERE ClientId IN ({CopilotsClientIds}))";

    [IntegrationFact]
    public async Task it_should_show_the_local_token_every_account_and_trade()
    {
        var info = (await RepositoryFor("local").GetDatasetInfo(default)).Single();

        Assert.Equal(await CountAsAdminAsync("trading.Account"), info.Accounts);
        Assert.Equal(await CountAsAdminAsync("trading.Trade"), info.Trades);
    }

    [IntegrationFact]
    public async Task it_should_show_a_named_token_only_its_own_clients_accounts_and_trades()
    {
        var info = (await RepositoryFor("copilot").GetDatasetInfo(default)).Single();

        Assert.Equal(await CountAsAdminAsync("trading.Account", CopilotsAccounts), info.Accounts);
        Assert.Equal(await CountAsAdminAsync("trading.Trade", CopilotsTrades), info.Trades);
        Assert.True(info.Accounts < await CountAsAdminAsync("trading.Account"));
    }

    [IntegrationFact]
    public async Task it_should_give_two_tokens_different_answers_to_the_same_question()
    {
        var copilotsClient = await AsAdminAsync<string>("SELECT FullName FROM trading.Client WHERE ClientId = 1");

        Assert.NotEmpty(await RepositoryFor("copilot").FindClients(copilotsClient, null, default));
        Assert.Empty(await RepositoryFor("claude").FindClients(copilotsClient, null, default));
    }

    // The same message as for a key that doesn't exist, so the error doesn't confirm that the client is there.
    [IntegrationFact]
    public async Task it_should_report_another_callers_client_as_unknown()
    {
        var claudesClient = await AsAdminAsync<Guid>("SELECT ClientKey FROM trading.Client WHERE ClientId = 2");
        var copilot = RepositoryFor("copilot");

        var hidden = await Assert.ThrowsAsync<ToolArgumentException>(() => copilot.GetAccounts(claudesClient, default));
        var missing = await Assert.ThrowsAsync<ToolArgumentException>(() => copilot.GetAccounts(Guid.NewGuid(), default));

        Assert.Equal(missing.Message, hidden.Message);
    }

    // The same message as for a key that doesn't exist, so the error doesn't confirm that the account is there.
    [IntegrationFact]
    public async Task it_should_report_another_callers_account_as_unknown()
    {
        var claudesAccount = await AsAdminAsync<Guid>("SELECT TOP 1 AccountKey FROM trading.Account WHERE ClientId = 2");
        var copilot = RepositoryFor("copilot");

        var hidden = await Assert.ThrowsAsync<ToolArgumentException>(() => copilot.GetPositions(claudesAccount, default));
        var missing = await Assert.ThrowsAsync<ToolArgumentException>(() => copilot.GetPositions(Guid.NewGuid(), default));

        Assert.Equal(missing.Message, hidden.Message);
    }

    // A client with holdings that only copilot (of the traders) sees: copilot and compliance see all its holdings,
    // claude and an unmapped caller are told the client is unknown, as for a key that doesn't exist.
    [IntegrationFact]
    public async Task it_should_show_a_clients_positions_only_to_callers_who_see_the_client()
    {
        var clientId = await AsAdminAsync<int>(
            "SELECT TOP 1 ClientId FROM trading.v_PositionValuation WHERE ClientId % 4 = 1 AND FullName NOT LIKE N'% Thompson' ORDER BY ClientId");
        var copilotsClient = await AsAdminAsync<Guid>($"SELECT ClientKey FROM trading.Client WHERE ClientId = {clientId}");
        var holdings = await CountAsAdminAsync("trading.v_PositionValuation", $"t.ClientId = {clientId}");

        Assert.True(holdings > 0);
        Assert.Equal(holdings, (await RepositoryFor("copilot").GetClientPositions(copilotsClient, default)).Count);
        Assert.Equal(holdings, (await RepositoryFor("compliance").GetClientPositions(copilotsClient, default)).Count);
        var missing = await Assert.ThrowsAsync<ToolArgumentException>(() => RepositoryFor("copilot").GetClientPositions(Guid.NewGuid(), default));
        foreach (var tokenName in new[] { "claude", "nobody" })
        {
            var hidden = await Assert.ThrowsAsync<ToolArgumentException>(() => RepositoryFor(tokenName).GetClientPositions(copilotsClient, default));
            Assert.Equal(missing.Message, hidden.Message);
        }
    }

    // A client no trader has, as the generator does for the clients in Antarctica: behind the information barrier.
    [IntegrationFact]
    public async Task it_should_show_compliance_a_client_that_no_trader_sees()
    {
        await IntegrationDatabase.ExecuteAsync("DELETE trading.CallerClient WHERE ClientId = 4", IntegrationDatabase.AdminConnectionString(_database));
        var hiddenClient = await AsAdminAsync<string>("SELECT FullName FROM trading.Client WHERE ClientId = 4");

        Assert.Empty(await RepositoryFor("copilot").FindClients(hiddenClient, null, default));
        Assert.NotEmpty(await RepositoryFor("compliance").FindClients(hiddenClient, null, default));
    }

    // A caller whose role the server couldn't settle (none, or two) gets no role in the session, and sees nothing,
    // even with rows in CallerClient.
    [IntegrationFact]
    public async Task it_should_show_nothing_to_a_caller_with_no_role()
    {
        var info = (await RepositoryFor("copilot", role: "None").GetDatasetInfo(default)).Single();

        Assert.Equal(0, info.Accounts);
    }

    // The throwaway data's notes have no embeddings, so they're replaced here with two notes and a made-up vector:
    // no model needed.
    [IntegrationFact]
    public async Task it_should_let_only_compliance_search_kyc_notes()
    {
        var vector = new float[384];
        vector[0] = 1;
        var json = JsonSerializer.Serialize(vector);
        await IntegrationDatabase.ExecuteAsync($"""
            DELETE trading.KycNote;
            INSERT trading.KycNote (ClientId, NoteDate, Author, Note, Embedding)
            VALUES (1, '2025-12-01', N'Test', N'Note for client 1', CAST(N'{json}' AS VECTOR(384))),
                   (2, '2025-12-01', N'Test', N'Note for client 2', CAST(N'{json}' AS VECTOR(384)));
            """, IntegrationDatabase.AdminConnectionString(_database));

        Assert.Equal(
            ["Note for client 1", "Note for client 2"],
            (await RepositoryFor("compliance").SearchKycNotes(vector, null, default)).Select(note => note.Note).Order());
        var refused = await Assert.ThrowsAsync<ToolArgumentException>(() => RepositoryFor("copilot").SearchKycNotes(vector, null, default));
        Assert.Equal("Only compliance can search KYC notes.", refused.Message);
    }

    // Two reports with one chunk each and a made-up vector: no model needed. Traders get the published one only.
    [IntegrationFact]
    public async Task it_should_show_draft_analyst_reports_to_compliance_only()
    {
        var vector = new float[384];
        vector[0] = 1;
        var json = JsonSerializer.Serialize(vector);
        await IntegrationDatabase.ExecuteAsync($"""
            DELETE trading.AnalystReportChunk; DELETE trading.AnalystReport;
            INSERT trading.AnalystReport (FileName, Title, Author, ReportDate, Status, Sector)
            VALUES (N'published.md', N'Published report', N'Test', '2025-12-01', N'Published', N'Energy'),
                   (N'draft.md',     N'Draft report',     N'Test', '2025-12-01', N'Draft',     N'Energy');
            INSERT trading.AnalystReportChunk (AnalystReportId, ChunkNumber, Heading, ChunkText, Embedding)
            SELECT AnalystReportId, 1, Title, Title, CAST(N'{json}' AS VECTOR(384)) FROM trading.AnalystReport;
            """, IntegrationDatabase.AdminConnectionString(_database));

        async Task<string[]> TitlesFor(string tokenName) =>
            [.. (await RepositoryFor(tokenName).SearchAnalystReports(vector, default)).Select(chunk => chunk.Title).Order()];

        Assert.Equal(["Draft report", "Published report"], await TitlesFor("compliance"));
        Assert.Equal(["Published report"], await TitlesFor("copilot"));
        Assert.Equal(["Published report"], await TitlesFor("nobody"));
    }

    // A trader whose only chunks have no embedding is told to embed them, but drafts without one don't count.
    [IntegrationFact]
    public async Task it_should_ask_for_embeddings_only_when_the_caller_s_own_chunks_lack_them()
    {
        var vector = new float[384];
        vector[0] = 1;
        var json = JsonSerializer.Serialize(vector);
        await IntegrationDatabase.ExecuteAsync($"""
            DELETE trading.AnalystReportChunk; DELETE trading.AnalystReport;
            INSERT trading.AnalystReport (FileName, Title, Author, ReportDate, Status, Sector)
            VALUES (N'published.md', N'Published report', N'Test', '2025-12-01', N'Published', N'Energy'),
                   (N'draft.md',     N'Draft report',     N'Test', '2025-12-01', N'Draft',     N'Energy');
            INSERT trading.AnalystReportChunk (AnalystReportId, ChunkNumber, Heading, ChunkText, Embedding)
            SELECT AnalystReportId, 1, Title, Title,
                   CASE WHEN Status = N'Published' THEN CAST(N'{json}' AS VECTOR(384)) END
            FROM   trading.AnalystReport;
            """, IntegrationDatabase.AdminConnectionString(_database));

        Assert.Single(await RepositoryFor("copilot").SearchAnalystReports(vector, default));
        var refused = await Assert.ThrowsAsync<ToolArgumentException>(() => RepositoryFor("compliance").SearchAnalystReports(vector, default));
        Assert.StartsWith("The analyst reports can't be searched yet", refused.Message);

        await IntegrationDatabase.ExecuteAsync("DELETE trading.AnalystReportChunk; DELETE trading.AnalystReport;",
            IntegrationDatabase.AdminConnectionString(_database));
        var notLoaded = await Assert.ThrowsAsync<ToolArgumentException>(() => RepositoryFor("copilot").SearchAnalystReports(vector, default));
        Assert.StartsWith("The analyst reports can't be searched yet", notLoaded.Message);
    }

    [IntegrationFact]
    public async Task it_should_show_nothing_to_an_unmapped_caller_or_one_with_no_identity()
    {
        foreach (var tokenName in new[] { "nobody", null })
        {
            var info = (await RepositoryFor(tokenName).GetDatasetInfo(default)).Single();

            Assert.Equal(0, info.Accounts);
            Assert.Equal(0, info.Trades);
        }
    }

    [IntegrationFact]
    public async Task it_should_still_show_the_admin_every_client()
    {
        Assert.Equal(10, await CountAsAdminAsync("trading.Client"));
    }

    // --reset deletes as the admin. If row-level security filtered the admin, the deletes would miss rows.
    [IntegrationFact]
    public async Task it_should_let_the_admin_replace_the_data()
    {
        var options = GeneratorOptions.Parse(
            ["--seed=7", "--years=1", "--instruments=5", "--clients=10", "--trades-per-account=5", "--end-date=2025-12-31"],
            "Server=unused;Database=unused", new DateTime(2026, 3, 15), Path.GetTempPath());

        var data = SyntheticData.Generate(options);

        await new DatabaseSeeder(IntegrationDatabase.AdminConnectionString(_database)).SeedAsync(data, clearExistingData: true);

        Assert.Equal(10, await CountAsAdminAsync("trading.Client"));
        Assert.Equal(data.CallerClients.Count, await CountAsAdminAsync("trading.CallerClient"));
    }
}
