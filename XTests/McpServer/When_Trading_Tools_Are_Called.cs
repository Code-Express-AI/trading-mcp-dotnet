using NSubstitute;
using TradingMcp.Audit;
using TradingMcp.Model;
using TradingMcp.Rag;
using TradingMcp.Repository;
using TradingMcp.Tools;

namespace XTests.McpServer;

public class When_Trading_Tools_Are_Called
{
    private readonly ITradingRepository _repository = Substitute.For<ITradingRepository>();
    private readonly RecordingAuditService _audit = new();
    private readonly ITextEmbedder _embedder = Substitute.For<ITextEmbedder>();
    private readonly TradingTools _tools;
    private const string AccountKey = "3f2b8c1e-7d4a-4e9b-9c61-2a5d8e0f4b17";
    private static readonly Guid Key = Guid.Parse(AccountKey);
    private const string NameMessage = "name may only contain letters, digits, spaces, apostrophes ('), hyphens and full stops.";
    private const string ClientKeyMessage = "clientKey must be the clientKey returned by find_clients, for example 8a1d5e3f-2c7b-4f90-a6e4-5b3c9d2e1f08.";
    private const string TickerMessage = "ticker may only contain letters and digits, for example 'BRIP'. Use search_instruments to find one.";

    public When_Trading_Tools_Are_Called()
    {
        _tools = new TradingTools(_repository, _audit, _embedder);
    }

    public static TheoryData<string, Func<TradingTools, Task>, string> InvalidCalls => new()
    {
        { "search_instruments", tools => tools.SearchInstruments(" "), "text must not be empty, for example 'MAR' or 'Pharma'." },
        { "search_instruments", tools => tools.SearchInstruments(new string('x', 101)), "text must be at most 100 characters." },
        { "get_price_history", tools => tools.GetPriceHistory(""), "ticker must not be empty. Use search_instruments to find one." },
        { "get_price_history", tools => tools.GetPriceHistory("MARPXXXXXXX"), "ticker must be at most 10 characters. Use search_instruments to find one." },
        { "get_price_history", tools => tools.GetPriceHistory("MARP", "2026-06-01", "2026-01-01"), "from must be on or before to." },
        { "get_price_history", tools => tools.GetPriceHistory("MARP", "1899-12-31"), "Dates must be between 1900-01-01 and 2100-12-31. Leave the date out for no limit, or call get_dataset_info for the dates available." },
        { "get_top_movers", tools => tools.GetTopMovers("9999-12-31"), "Dates must be between 1900-01-01 and 2100-12-31. Leave the date out for no limit, or call get_dataset_info for the dates available." },
        { "get_top_movers", tools => tools.GetTopMovers("30/06/2026"), "date must be a date in yyyy-MM-dd format, for example 2026-06-30." },
        { "get_top_movers", tools => tools.GetTopMovers(count: 0), "count must be between 1 and 20." },
        { "get_top_movers", tools => tools.GetTopMovers(count: 21), "count must be between 1 and 20." },
        { "search_kyc_notes", tools => tools.SearchKycNotes(" ab "), "question must be at least 3 characters, for example 'source of funds concerns'." },
        { "search_kyc_notes", tools => tools.SearchKycNotes(null!), "question must be at least 3 characters, for example 'source of funds concerns'." },
        { "search_kyc_notes", tools => tools.SearchKycNotes(new string('x', 501)), "question must be at most 500 characters." },
        { "search_kyc_notes", tools => tools.SearchKycNotes("source of funds", "a"), "clientName must be at least 2 characters, for example 'Thompson', or left out." },
        { "search_kyc_notes", tools => tools.SearchKycNotes("source of funds", new string('x', 101)), "clientName must be at most 100 characters." },
        { "search_kyc_notes", tools => tools.SearchKycNotes("source of funds", "%%"), "clientName may only contain letters, digits, spaces, apostrophes ('), hyphens and full stops." },
        { "search_analyst_reports", tools => tools.SearchAnalystReports(" ab "), "question must be at least 3 characters, for example 'outlook for banks'." },
        { "search_analyst_reports", tools => tools.SearchAnalystReports(null!), "question must be at least 3 characters, for example 'outlook for banks'." },
        { "search_analyst_reports", tools => tools.SearchAnalystReports(new string('x', 501)), "question must be at most 500 characters." },
        { "find_clients", tools => tools.FindClients("a"), "name must be at least 2 characters, for example 'Thompson'." },
        { "find_clients", tools => tools.FindClients(" a "), "name must be at least 2 characters, for example 'Thompson'." },
        { "find_clients", tools => tools.FindClients(null!), "Give name (at least 2 characters, for example 'Thompson'), country (for example 'United Kingdom'), or both." },
        { "find_clients", tools => tools.FindClients(" ", " "), "Give name (at least 2 characters, for example 'Thompson'), country (for example 'United Kingdom'), or both." },
        { "find_clients", tools => tools.FindClients("a", "Antarctica"), "name must be at least 2 characters, for example 'Thompson'." },
        { "find_clients", tools => tools.FindClients(country: new string('x', 51)), "country must be at most 50 characters." },
        { "find_clients", tools => tools.FindClients(country: "%"), "country may only contain letters, digits, spaces, apostrophes ('), hyphens and full stops." },
        { "find_clients", tools => tools.FindClients(new string('x', 101)), "name must be at most 100 characters." },
        // Characters the SQL collation ignores: two of them would otherwise match every client.
        { "find_clients", tools => tools.FindClients("﻿﻿"), NameMessage },
        { "find_clients", tools => tools.FindClients("‍‍"), NameMessage },
        { "find_clients", tools => tools.FindClients("⁠⁠"), NameMessage },
        { "find_clients", tools => tools.FindClients("͏͏"), NameMessage },
        { "find_clients", tools => tools.FindClients("\0\0"), NameMessage },
        { "find_clients", tools => tools.FindClients("șș"), NameMessage },
        { "find_clients", tools => tools.FindClients("\uD800\uD800"), NameMessage },
        { "find_clients", tools => tools.FindClients("%%"), NameMessage },
        { "get_accounts", tools => tools.GetAccounts("45"), ClientKeyMessage },
        { "get_accounts", tools => tools.GetAccounts(null!), ClientKeyMessage },
        { "get_client_positions", tools => tools.GetClientPositions("45"), ClientKeyMessage },
        { "search_instruments", tools => tools.SearchInstruments("﻿﻿"), "text may only contain letters, digits, spaces, apostrophes ('), hyphens and full stops." },
        { "get_price_history", tools => tools.GetPriceHistory("BRIP﻿"), TickerMessage },
        { "list_trades", tools => tools.ListTrades(AccountKey, ticker: "BRIP﻿"), TickerMessage },
        { "list_trades", tools => tools.ListTrades("45"), "accountKey must be the accountKey returned by get_accounts, for example 3f2b8c1e-7d4a-4e9b-9c61-2a5d8e0f4b17." },
        { "list_trades", tools => tools.ListTrades(""), "accountKey must be the accountKey returned by get_accounts, for example 3f2b8c1e-7d4a-4e9b-9c61-2a5d8e0f4b17." },
        { "list_trades", tools => tools.ListTrades(AccountKey, "2026-06-01", "2026-01-01"), "from must be on or before to." },
        { "list_trades", tools => tools.ListTrades(AccountKey, to: "2101-01-01"), "Dates must be between 1900-01-01 and 2100-12-31. Leave the date out for no limit, or call get_dataset_info for the dates available." },
        { "list_trades", tools => tools.ListTrades(AccountKey, from: "last month"), "from must be a date in yyyy-MM-dd format, for example 2026-06-30." },
        { "list_trades", tools => tools.ListTrades(AccountKey, to: "2026-02-30"), "to must be a date in yyyy-MM-dd format, for example 2026-06-30." },
        { "list_trades", tools => tools.ListTrades(AccountKey, page: 0), "page must be between 1 and 1000." },
        { "list_trades", tools => tools.ListTrades(AccountKey, page: 1001), "page must be between 1 and 1000." },
        { "list_trades", tools => tools.ListTrades(AccountKey, ticker: "MARPXXXXXXX"), "ticker must be at most 10 characters. Use search_instruments to find one." },
        { "get_positions", tools => tools.GetPositions(null!), "accountKey must be the accountKey returned by get_accounts, for example 3f2b8c1e-7d4a-4e9b-9c61-2a5d8e0f4b17." },
        { "get_portfolio_summary", tools => tools.GetPortfolioSummary("not-a-key"), "accountKey must be the accountKey returned by get_accounts, for example 3f2b8c1e-7d4a-4e9b-9c61-2a5d8e0f4b17." }
    };

    [Theory]
    [MemberData(nameof(InvalidCalls))]
    public async Task it_should_reject_invalid_arguments_with_a_message_for_the_model_without_calling_the_database(
        string toolName, Func<TradingTools, Task> call, string expectedMessage)
    {
        var exception = await Assert.ThrowsAsync<ToolArgumentException>(() => call(_tools));

        Assert.Equal(expectedMessage, exception.Message);
        Assert.Equal(toolName, _audit.ToolName);
        Assert.Empty(_repository.ReceivedCalls());
    }

    [Fact]
    public async Task it_should_return_the_repository_results_through_the_audit_wrapper()
    {
        IReadOnlyList<DatasetInfo> expected = [new DatasetInfo(DateTime.UnixEpoch, DateTime.UnixEpoch, 1, 2, 3)];
        _repository.GetDatasetInfo(Arg.Any<CancellationToken>()).Returns(expected);

        var result = await _tools.GetDatasetInfo();

        Assert.Same(expected, result);
        Assert.Equal("get_dataset_info", _audit.ToolName);
    }

    [Fact]
    public async Task it_should_pass_every_argument_and_the_cancellation_token_to_the_repository()
    {
        using var cancellation = new CancellationTokenSource();

        await _tools.ListTrades(AccountKey, "2026-01-01", "2026-06-30", "MARP", 3, cancellation.Token);

        await _repository.Received(1).ListTrades(Key, new DateOnly(2026, 1, 1), new DateOnly(2026, 6, 30), "MARP", 3, cancellation.Token);
        Assert.Equal("list_trades", _audit.ToolName);
        Assert.Equal(new { accountKey = AccountKey, from = "2026-01-01", to = "2026-06-30", ticker = "MARP", page = 3 }.ToString(),
            _audit.Arguments?.ToString());
    }

    [Fact]
    public async Task it_should_call_the_repository_once_for_each_tool_with_valid_arguments()
    {
        await _tools.GetDatasetInfo();
        await _tools.SearchInstruments("MAR");
        await _tools.GetPriceHistory("MARP", "2026-01-01", "2026-06-30");
        await _tools.GetTopMovers("2026-06-30", 5);
        await _tools.FindClients("Smith");
        await _tools.GetAccounts(AccountKey);
        await _tools.ListTrades(AccountKey);
        await _tools.GetPositions(AccountKey);
        await _tools.GetClientPositions(AccountKey);
        await _tools.GetPortfolioSummary(AccountKey);

        await _repository.Received(1).GetDatasetInfo(Arg.Any<CancellationToken>());
        await _repository.Received(1).SearchInstruments("MAR", Arg.Any<CancellationToken>());
        await _repository.Received(1).GetPriceHistory("MARP", new DateOnly(2026, 1, 1), new DateOnly(2026, 6, 30), Arg.Any<CancellationToken>());
        await _repository.Received(1).GetTopMovers(new DateOnly(2026, 6, 30), 5, Arg.Any<CancellationToken>());
        await _repository.Received(1).FindClients("Smith", null, Arg.Any<CancellationToken>());
        await _repository.Received(1).GetAccounts(Key, Arg.Any<CancellationToken>());
        await _repository.Received(1).ListTrades(Key, null, null, null, 1, Arg.Any<CancellationToken>());
        await _repository.Received(1).GetPositions(Key, Arg.Any<CancellationToken>());
        await _repository.Received(1).GetClientPositions(Key, Arg.Any<CancellationToken>());
        await _repository.Received(1).GetPortfolioSummary(Key, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task it_should_treat_a_null_or_blank_optional_argument_as_left_out()
    {
        await _tools.ListTrades(AccountKey, null!, " ", null!);

        await _repository.Received(1).ListTrades(Key, null, null, null, 1, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task it_should_accept_the_boundary_values()
    {
        await _tools.GetTopMovers(count: 1);
        await _tools.GetTopMovers(count: 20);
        await _tools.FindClients("Al");
        await _tools.ListTrades(AccountKey, page: 1000);
        await _tools.SearchInstruments(new string('x', 100));
        await _tools.FindClients(new string('x', 100));
        await _tools.FindClients(country: new string('x', 50));
        await _tools.GetPriceHistory(new string('X', 10));
        await _tools.ListTrades(AccountKey, ticker: new string('X', 10));
        await _tools.GetPriceHistory("MARP", "1900-01-01", "2100-12-31");

        Assert.Equal(10, _repository.ReceivedCalls().Count());
    }

    [Theory]
    [InlineData("O'Brien", "O'Brien")]
    [InlineData("Smith-Jones", "Smith-Jones")]
    [InlineData("St. John", "St. John")]
    [InlineData("Łukasz", "Łukasz")]
    [InlineData("José", "José")]
    [InlineData("José", "José")] // the accent sent as a separate combining character
    public async Task it_should_pass_real_names_to_the_repository_with_accents_composed(string name, string expected)
    {
        await _tools.FindClients(name);

        await _repository.Received(1).FindClients(expected, null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task it_should_find_clients_by_country_alone()
    {
        await _tools.FindClients(country: " Antarctica ");

        await _repository.Received(1).FindClients(null, "Antarctica", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task it_should_search_kyc_notes_with_the_question_s_embedding_and_redact_what_comes_back()
    {
        var embedding = new float[TextEmbedder.Dimensions];
        _embedder.Embed("source of funds").Returns(embedding);
        _repository.SearchKycNotes(embedding, "Thompson", Arg.Any<CancellationToken>()).Returns(
        [
            new KycNote("Giovanny Thompson", new DateTime(2026, 11, 3), "Dana Whitfield, Compliance",
                "Passport P1234567 checked. DOB 06/14/1985. Contact +1 202-555-0143, giovanny.thompson@example.com.", 0.512m)
        ]);

        var notes = await _tools.SearchKycNotes("source of funds", " Thompson ");

        Assert.Equal("search_kyc_notes", _audit.ToolName);
        var note = Assert.Single(notes);
        Assert.Equal("Passport [passport] checked. DOB [date]. Contact [phone], [email].", note.Note);
        Assert.Equal("Giovanny Thompson", note.ClientName);
    }

    [Fact]
    public async Task it_should_search_every_client_s_notes_when_no_client_name_is_given()
    {
        _embedder.Embed(Arg.Any<string>()).Returns(new float[TextEmbedder.Dimensions]);
        _repository.SearchKycNotes(Arg.Any<float[]>(), Arg.Any<string?>(), Arg.Any<CancellationToken>()).Returns([]);

        await _tools.SearchKycNotes("source of funds", " ");

        await _repository.Received(1).SearchKycNotes(Arg.Any<float[]>(), null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task it_should_tell_the_model_how_to_get_the_embedding_model_when_it_is_missing()
    {
        _embedder.Embed(Arg.Any<string>()).Returns(_ => throw new EmbeddingModelNotFoundException(".cache/all-MiniLM-L6-v2"));

        var exception = await Assert.ThrowsAsync<ToolArgumentException>(() => _tools.SearchKycNotes("source of funds"));

        Assert.Equal(
            "The KYC notes can't be searched yet: the embedding model isn't downloaded. " +
            "Ask the user to run: dotnet run --project DataGenerator -- --embeddings-only",
            exception.Message);
        await _repository.DidNotReceiveWithAnyArgs().SearchKycNotes(default!, default, default);
    }

    [Fact]
    public async Task it_should_search_analyst_reports_with_the_question_s_embedding()
    {
        var embedding = new float[TextEmbedder.Dimensions];
        _embedder.Embed("outlook for banks").Returns(embedding);
        _repository.SearchAnalystReports(embedding, Arg.Any<CancellationToken>()).Returns(
        [
            new AnalystReportChunk("Banks and insurers when rates fall", "Hamish Grant, Financials Research", new DateTime(2026, 11, 17),
                "Published", "Financials", "Banks and insurers when rates fall > Banks\n\nBanks that rely mostly on lending...", 0.612m)
        ]);

        var chunks = await _tools.SearchAnalystReports("outlook for banks");

        Assert.Equal("search_analyst_reports", _audit.ToolName);
        Assert.Equal("Hamish Grant, Financials Research", Assert.Single(chunks).Author);
    }

    [Fact]
    public async Task it_should_tell_the_model_how_to_get_the_embedding_model_for_the_analyst_reports()
    {
        _embedder.Embed(Arg.Any<string>()).Returns(_ => throw new EmbeddingModelNotFoundException(".cache/all-MiniLM-L6-v2"));

        var exception = await Assert.ThrowsAsync<ToolArgumentException>(() => _tools.SearchAnalystReports("outlook for banks"));

        Assert.StartsWith("The analyst reports can't be searched yet: the embedding model isn't downloaded.", exception.Message);
        await _repository.DidNotReceiveWithAnyArgs().SearchAnalystReports(default!, default);
    }

    private sealed class RecordingAuditService : IAuditService
    {
        public string? ToolName { get; private set; }
        public object? Arguments { get; private set; }

        public Task<IReadOnlyList<T>> RunAsync<T>(string tool, object args, Func<Task<IReadOnlyList<T>>> action)
        {
            ToolName = tool;
            Arguments = args;
            return action();
        }
    }
}
