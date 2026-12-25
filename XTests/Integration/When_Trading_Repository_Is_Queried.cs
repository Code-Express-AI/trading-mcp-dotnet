using System.Text.Json;
using Microsoft.Data.SqlClient;
using TradingMcp.Repository;
using TradingMcp.Tools;

namespace XTests.Integration;

// Calls every stored procedure as mcp_reader, exactly as the MCP server does, against the demo database.
[Trait("Category", "Integration")]
public class When_Trading_Repository_Is_Queried
{
    private readonly TradingRepository _repository = IntegrationDatabase.RepositoryFor("local");

    // Fixtures are looked up as sa, so the tests work with whatever data the generator produced.
    private static Task<string> AnyTickerAsync() =>
        IntegrationDatabase.QueryScalarAsync<string>("SELECT TOP 1 Ticker FROM trading.Instrument ORDER BY Ticker");

    private static Task<Guid> AnAccountWithPositionsAsync() =>
        IntegrationDatabase.QueryScalarAsync<Guid>(
            "SELECT TOP 1 a.AccountKey FROM trading.v_Position p JOIN trading.Account a ON a.AccountId = p.AccountId ORDER BY a.AccountId");

    private static Task<string> ClientNameAsync(Guid accountKey) =>
        IntegrationDatabase.QueryScalarAsync<string>(
            $"SELECT c.FullName FROM trading.Account a JOIN trading.Client c ON c.ClientId = a.ClientId WHERE a.AccountKey = '{accountKey}'");

    [IntegrationFact]
    public async Task it_should_map_the_results_of_every_stored_procedure()
    {
        var ticker = await AnyTickerAsync();
        var accountKey = await AnAccountWithPositionsAsync();
        var clientName = await ClientNameAsync(accountKey);

        Assert.NotEmpty(await _repository.GetDatasetInfo(default));
        Assert.NotEmpty(await _repository.SearchInstruments(ticker[..3], default));
        Assert.NotEmpty(await _repository.GetPriceHistory(ticker, null, null, default));
        Assert.NotEmpty(await _repository.GetTopMovers(null, 5, default));
        var client = Assert.Single(await _repository.FindClients(clientName, null, default), c => c.ClientName == clientName);
        Assert.Contains(await _repository.GetAccounts(client.ClientKey, default), account => account.AccountKey == accountKey);
        Assert.NotEmpty(await _repository.ListTrades(accountKey, null, null, null, 1, default));
        Assert.NotEmpty(await _repository.GetPositions(accountKey, default));
        Assert.Contains(await _repository.GetClientPositions(client.ClientKey, default), position => position.AccountKey == accountKey);
        Assert.Contains(await _repository.GetPortfolioSummary(accountKey, default), summary => summary.Sector == "TOTAL");
    }

    // A note's own vector as the question finds that note first, with similarity 1, so no model is needed.
    // The note comes back as written: the server, not the database, redacts it.
    [IntegrationFact]
    public async Task it_should_find_a_kyc_note_by_its_embedding()
    {
        var embedding = await IntegrationDatabase.QueryScalarAsync<string?>(
            "SELECT TOP 1 CAST(Embedding AS NVARCHAR(MAX)) FROM trading.KycNote WHERE Embedding IS NOT NULL ORDER BY KycNoteId");
        Assert.SkipWhen(embedding is null, "The KYC notes have no embeddings. Run: dotnet run --project DataGenerator -- --embeddings-only");

        var notes = await _repository.SearchKycNotes(JsonSerializer.Deserialize<float[]>(embedding!)!, "Thompson", default);

        var closest = notes[0];
        Assert.Equal("Giovanny Thompson", closest.ClientName);
        Assert.Equal(1.000m, closest.Similarity);
        Assert.Contains("P1234567", closest.Note);
    }

    // A chunk's own vector as the question finds that chunk first, with similarity 1, so no model is needed.
    [IntegrationFact]
    public async Task it_should_find_an_analyst_report_chunk_by_its_embedding()
    {
        var embedding = await IntegrationDatabase.QueryScalarAsync<string?>("""
            SELECT TOP 1 CAST(k.Embedding AS NVARCHAR(MAX))
            FROM   trading.AnalystReportChunk k JOIN trading.AnalystReport r ON r.AnalystReportId = k.AnalystReportId
            WHERE  k.Embedding IS NOT NULL AND r.FileName = N'healthcare-medicine-access-bill.md'
            ORDER BY k.ChunkNumber
            """);
        Assert.SkipWhen(embedding is null, "The analyst reports aren't embedded. Run: dotnet run --project DataGenerator -- --embeddings-only");

        var chunks = await _repository.SearchAnalystReports(JsonSerializer.Deserialize<float[]>(embedding!)!, default);

        var closest = chunks[0];
        Assert.Equal("The Medicine Access Bill and what it means for pharma", closest.Title);
        Assert.Equal("Sofia Reyes, Healthcare Research", closest.Author);
        Assert.Equal(("Published", "Healthcare"), (closest.Status, closest.Sector));
        Assert.Equal(1.000m, closest.Similarity);
        Assert.InRange(chunks.Count, 1, 10);
    }

    [IntegrationFact]
    public async Task it_should_find_the_planted_clients_by_country()
    {
        var clients = await _repository.FindClients(null, "Antarctica", default);

        Assert.Equal(
            ["Desmond Quayle", "Ingrid Halvorsen", "Margot Ellery", "Nils Penguin"],
            clients.Select(client => client.ClientName).Order());
    }

    [IntegrationFact]
    public async Task it_should_refuse_a_country_with_no_clients()
    {
        var exception = await Assert.ThrowsAsync<ToolArgumentException>(() => _repository.FindClients(null, "Atlantis", default));

        Assert.Equal("No clients in that country. Use the country's full English name, for example 'United Kingdom'.", exception.Message);
    }

    [IntegrationFact]
    public async Task it_should_mask_account_numbers_for_the_mcp_reader()
    {
        var clientName = await ClientNameAsync(await AnAccountWithPositionsAsync());

        var client = Assert.Single(await _repository.FindClients(clientName, null, default), c => c.ClientName == clientName);
        var accounts = await _repository.GetAccounts(client.ClientKey, default);

        Assert.NotEmpty(accounts);
        Assert.All(accounts, account => Assert.Contains("XXXXX", account.AccountNumber));
    }

    [IntegrationFact]
    public async Task it_should_treat_like_wildcards_in_search_text_as_literal_characters()
    {
        Assert.Empty(await _repository.FindClients("%%", null, default));
        Assert.Empty(await _repository.FindClients("__", null, default));
        Assert.Empty(await _repository.SearchInstruments("%", default));
        Assert.Empty(await _repository.SearchInstruments("_", default));
    }

    [IntegrationFact]
    public async Task it_should_report_an_unknown_ticker_as_an_argument_problem_for_the_model()
    {
        var exception = await Assert.ThrowsAsync<ToolArgumentException>(() => _repository.GetPriceHistory("NOPE", null, null, default));

        Assert.Equal("Unknown ticker. Use search_instruments to find the right one.", exception.Message);
    }

    [IntegrationFact]
    public async Task it_should_report_a_date_before_the_data_as_an_argument_problem_for_the_model()
    {
        var exception = await Assert.ThrowsAsync<ToolArgumentException>(() => _repository.GetTopMovers(new DateOnly(1900, 1, 1), 5, default));

        Assert.Equal("No prices on or before this date. Call get_dataset_info for the available range.", exception.Message);
    }

    [IntegrationFact]
    public async Task it_should_report_an_unknown_account_as_an_argument_problem_for_the_model()
    {
        var exception = await Assert.ThrowsAsync<ToolArgumentException>(() => _repository.GetPositions(Guid.NewGuid(), default));

        Assert.Equal("Unknown accountKey. Use get_accounts to look it up.", exception.Message);
    }

    [IntegrationFact]
    public async Task it_should_report_an_unknown_client_as_an_argument_problem_for_the_model()
    {
        var exception = await Assert.ThrowsAsync<ToolArgumentException>(() => _repository.GetAccounts(Guid.NewGuid(), default));

        Assert.Equal("Unknown clientKey. Use find_clients to look it up.", exception.Message);
    }

    [IntegrationFact]
    public async Task it_should_report_an_unknown_client_for_client_positions_as_an_argument_problem_for_the_model()
    {
        var exception = await Assert.ThrowsAsync<ToolArgumentException>(() => _repository.GetClientPositions(Guid.NewGuid(), default));

        Assert.Equal("Unknown clientKey. Use find_clients to look it up.", exception.Message);
    }

    // Internal integer keys never leave the database; procedures return a GUID <Name>Key instead.
    [IntegrationFact]
    public async Task it_should_never_return_an_internal_id_column()
    {
        var idColumns = await IntegrationDatabase.QueryScalarAsync<string>("""
            SELECT ISNULL(STRING_AGG(p.name + '.' + r.name COLLATE DATABASE_DEFAULT, ', '), '')
            FROM   sys.procedures p
            CROSS APPLY sys.dm_exec_describe_first_result_set_for_object(p.object_id, 0) r
            WHERE  SCHEMA_NAME(p.schema_id) = 'mcp' AND r.name LIKE '%Id'
            """);

        Assert.Equal("", idColumns);
    }

    // WriteAudit always writes Source 'server', so mcp_reader can't forge a procedure's row through it.
    [IntegrationFact]
    public async Task it_should_write_a_server_audit_row()
    {
        const string countSql = """
            SELECT COUNT(*) FROM trading.AuditLog
            WHERE Caller = 'integration-test' AND Source = N'server' AND DatabaseUser = N'mcp_reader' AND CallerKey = N'local' AND Role = N'Compliance'
            """;
        var before = await IntegrationDatabase.QueryScalarAsync<int>(countSql);

        await _repository.WriteAuditAsync("integration-test", "get_dataset_info", "{}", 1, 5, success: true, error: null,
            host: null, toolCallId: null);

        Assert.Equal(before + 1, await IntegrationDatabase.QueryScalarAsync<int>(countSql));
    }

    // One tool call leaves two audit rows, the procedure's and the server's. The request ID links them; the server's
    // row also says which host sent the call and the model's ID for it.
    [IntegrationFact]
    public async Task it_should_give_both_audit_rows_of_a_call_the_same_request_id()
    {
        using var request = new System.Diagnostics.Activity("tool call").Start();
        var requestId = request.TraceId.ToHexString();

        await _repository.GetDatasetInfo(default);
        await _repository.WriteAuditAsync("integration-test", "get_dataset_info", "{}", 1, 5, success: true, error: null,
            host: "claude-code 2.1.346", toolCallId: "toolu_integration");

        var rows = await IntegrationDatabase.QueryScalarAsync<string>($"""
            SELECT STRING_AGG(CONCAT(Source, ' ', ToolName, ' ', ISNULL(Host, '-'), ' ', ISNULL(ToolCallId, '-')), ' | ')
                   WITHIN GROUP (ORDER BY AuditId)
            FROM   trading.AuditLog
            WHERE  RequestId = '{requestId}'
            """);
        Assert.Equal("procedure mcp.GetDatasetInfo - - | server get_dataset_info claude-code 2.1.346 toolu_integration", rows);
    }
}
