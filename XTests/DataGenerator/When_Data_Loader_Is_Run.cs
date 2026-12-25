using TradingDataGenerator;
using TradingDataGenerator.Database;
using TradingDataGenerator.Models;
using TradingDataGenerator.Rag;

namespace XTests.DataGenerator;

public class When_Data_Loader_Is_Run : IDisposable
{
    private const string ConnectionString = "Server=localhost,1433;Database=TradingDemo;User ID=sa;Password=Secret-123";
    private static readonly string[] SmallDataSet = ["--years=1", "--instruments=2", "--clients=2", "--trades-per-account=2"];

    private readonly TempDirectory _directory = new();
    private readonly StringWriter _output = new();
    private readonly StringWriter _errorOutput = new();

    public void Dispose() => _directory.Dispose();

    [Theory]
    [InlineData("--help")]
    [InlineData("-h")]
    public async Task it_should_print_help_without_needing_a_connection_string(string helpOption)
    {
        var seederCreated = false;
        var loader = new DataLoader(_ => { seederCreated = true; return new FakeDatabaseSeeder(); }, _output, _errorOutput);

        var exitCode = await loader.RunAsync([helpOption, "--unknown-option"], environmentConnectionString: null, _directory.Path);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Contains("Usage:", _output.ToString());
        Assert.Empty(_errorOutput.ToString());
        Assert.False(seederCreated);
    }

    [Fact]
    public async Task it_should_return_invalid_options_without_touching_the_database_when_an_option_is_invalid()
    {
        var seederCreated = false;
        var loader = new DataLoader(_ => { seederCreated = true; return new FakeDatabaseSeeder(); }, _output, _errorOutput);

        var exitCode = await loader.RunAsync(["--instruments=0"], ConnectionString, _directory.Path);

        Assert.Equal(ExitCodes.InvalidOptions, exitCode);
        Assert.Equal("--instruments must be between 1 and 375.", _errorOutput.ToString().Trim());
        Assert.False(seederCreated);
    }

    [Fact]
    public async Task it_should_seed_an_empty_database_without_clearing_it()
    {
        var seeder = new FakeDatabaseSeeder(containsData: false);
        var loader = new DataLoader(connectionString =>
        {
            Assert.Equal(ConnectionString, connectionString);
            return seeder;
        }, _output, _errorOutput);

        var exitCode = await loader.RunAsync(SmallDataSet, ConnectionString, _directory.Path);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.NotNull(seeder.SeededData);
        Assert.False(seeder.ClearedExistingData);
    }

    [Fact]
    public async Task it_should_refuse_to_seed_a_database_that_already_contains_data_without_reset()
    {
        var seeder = new FakeDatabaseSeeder(containsData: true);
        var loader = new DataLoader(_ => seeder, _output, _errorOutput);

        var exitCode = await loader.RunAsync(SmallDataSet, ConnectionString, _directory.Path);

        Assert.Equal(ExitCodes.DatabaseAlreadyContainsData, exitCode);
        Assert.Equal(
            "The database already contains data. Run again with --reset to delete it and load new data.",
            _errorOutput.ToString().Trim());
        Assert.Null(seeder.SeededData);
    }

    [Fact]
    public async Task it_should_clear_and_reseed_a_database_that_already_contains_data_with_reset()
    {
        var seeder = new FakeDatabaseSeeder(containsData: true);
        var loader = new DataLoader(_ => seeder, _output, _errorOutput);

        var exitCode = await loader.RunAsync([.. SmallDataSet, "--reset"], ConnectionString, _directory.Path);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.NotNull(seeder.SeededData);
        Assert.True(seeder.ClearedExistingData);
    }

    // Makes a real connection attempt to a port nothing listens on.
    [Fact]
    [Trait("Category", "Integration")]
    public async Task it_should_explain_the_problem_when_sql_server_cannot_be_reached()
    {
        var loader = new DataLoader(connectionString => new DatabaseSeeder(connectionString), _output, _errorOutput);

        var exitCode = await loader.RunAsync([], "Server=127.0.0.1,1;Database=TradingDemo;User ID=sa;Password=x;Connect Timeout=5", _directory.Path);

        Assert.Equal(ExitCodes.DatabaseError, exitCode);
        Assert.StartsWith("Couldn't connect to SQL Server at 127.0.0.1,1.", _errorOutput.ToString());
    }

    [Fact]
    public async Task it_should_load_the_data_without_embeddings_by_default()
    {
        var seeder = new FakeDatabaseSeeder();
        var loader = new DataLoader(_ => seeder, _output, _errorOutput, FailIfEmbedderLoaded);

        var exitCode = await loader.RunAsync(SmallDataSet, ConnectionString, _directory.Path);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.NotNull(seeder.SeededData);
        Assert.Empty(seeder.SavedEmbeddings);
    }

    [Fact]
    public async Task it_should_load_the_data_without_embeddings_with_data_only()
    {
        var seeder = new FakeDatabaseSeeder();
        var loader = new DataLoader(_ => seeder, _output, _errorOutput, FailIfEmbedderLoaded);

        var exitCode = await loader.RunAsync([.. SmallDataSet, "--data-only"], ConnectionString, _directory.Path);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.NotNull(seeder.SeededData);
        Assert.Empty(seeder.SavedEmbeddings);
    }

    [Fact]
    public async Task it_should_embed_the_redacted_notes_without_loading_data_with_embeddings_only()
    {
        var seeder = new FakeDatabaseSeeder(containsData: true) { NotesWithoutEmbeddings = [(7, "DOB 06/14/1985. Source of funds: salary.")] };
        var embeddedTexts = new List<string>();
        var loader = new DataLoader(_ => seeder, _output, _errorOutput, FakeEmbedder(embeddedTexts), KycNotesOnly);

        var exitCode = await loader.RunAsync(["--embeddings-only"], ConnectionString, _directory.Path);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Null(seeder.SeededData);
        Assert.Equal(["DOB [date]. Source of funds: salary."], embeddedTexts);
        Assert.Equal([7], seeder.SavedEmbeddings);
    }

    [Fact]
    public async Task it_should_load_the_data_and_then_embed_the_notes_with_all()
    {
        var seeder = new FakeDatabaseSeeder { NotesWithoutEmbeddings = [(1, "Annual review.")] };
        var loader = new DataLoader(_ => seeder, _output, _errorOutput, FakeEmbedder([]), KycNotesOnly);

        var exitCode = await loader.RunAsync([.. SmallDataSet, "--all"], ConnectionString, _directory.Path);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.NotNull(seeder.SeededData);
        Assert.Equal([1], seeder.SavedEmbeddings);
    }

    [Fact]
    public async Task it_should_refuse_to_embed_when_there_is_no_data()
    {
        var seeder = new FakeDatabaseSeeder(containsData: false);
        var loader = new DataLoader(_ => seeder, _output, _errorOutput, FailIfEmbedderLoaded);

        var exitCode = await loader.RunAsync(["--embeddings-only"], ConnectionString, _directory.Path);

        Assert.Equal(ExitCodes.NoDataToEmbed, exitCode);
        Assert.Equal("There's no data to embed yet. Load it first: dotnet run --project DataGenerator", _errorOutput.ToString().Trim());
    }

    [Fact]
    public async Task it_should_not_load_the_model_when_every_note_already_has_an_embedding()
    {
        var seeder = new FakeDatabaseSeeder(containsData: true);
        var loader = new DataLoader(_ => seeder, _output, _errorOutput, FailIfEmbedderLoaded, KycNotesOnly);

        var exitCode = await loader.RunAsync(["--embeddings-only"], ConnectionString, _directory.Path);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Contains("All KYC notes already have embeddings.", _output.ToString());
    }

    [Fact]
    public async Task it_should_explain_a_failed_model_download()
    {
        var seeder = new FakeDatabaseSeeder(containsData: true) { NotesWithoutEmbeddings = [(1, "Annual review.")] };
        var loader = new DataLoader(_ => seeder, _output, _errorOutput, _ => throw new HttpRequestException("No such host is known."));

        var exitCode = await loader.RunAsync(["--embeddings-only"], ConnectionString, _directory.Path);

        Assert.Equal(ExitCodes.ModelDownloadFailed, exitCode);
        Assert.StartsWith("Couldn't download the embedding model: No such host is known.", _errorOutput.ToString());
    }

    [Fact]
    public async Task it_should_load_missing_text_from_files_before_embedding_it_without_redacting()
    {
        var seeder = new FakeDatabaseSeeder(containsData: true) { NotesWithoutEmbeddings = [(3, "Report dated 2026-01-05.")] };
        var embeddedTexts = new List<string>();
        int? countedTokens = null;
        EmbeddedTable reports = new("analyst reports", "trading.AnalystReportChunk", "AnalystReportChunkId", "ChunkText", Redact: false,
            LoadMissingText: (_, countTokens) => { countedTokens = countTokens("four"); return Task.CompletedTask; });
        var loader = new DataLoader(_ => seeder, _output, _errorOutput, FakeEmbedder(embeddedTexts), [reports]);

        var exitCode = await loader.RunAsync(["--embeddings-only"], ConnectionString, _directory.Path);

        Assert.Equal(ExitCodes.Success, exitCode);
        Assert.Equal(["trading.AnalystReportChunk"], seeder.TablesLoaded);
        Assert.Equal(4, countedTokens);
        Assert.Equal(["Report dated 2026-01-05."], embeddedTexts);
        Assert.Contains("Done. 1 analyst reports can now be searched by meaning.", _output.ToString());
    }

    // The KYC notes alone: the other tables' loaders read files into a real database, which the fake seeder hasn't got.
    private static readonly EmbeddedTable[] KycNotesOnly = [.. EmbeddedTables.All.Where(table => table.Table == "trading.KycNote")];

    private static Task<LoadedModel> FailIfEmbedderLoaded(string modelDirectory) =>
        throw new InvalidOperationException("The embedding model shouldn't be loaded.");

    private static Func<string, Task<LoadedModel>> FakeEmbedder(List<string> embeddedTexts) =>
        _ => Task.FromResult(new LoadedModel(
            text =>
            {
                embeddedTexts.Add(text);
                return new float[384];
            },
            text => text.Length));

    private sealed class FakeDatabaseSeeder(bool containsData = false) : IDatabaseSeeder
    {
        public GeneratedData? SeededData { get; private set; }
        public bool ClearedExistingData { get; private set; }
        public List<(int KycNoteId, string Note)> NotesWithoutEmbeddings { get; init; } = [];
        public List<int> SavedEmbeddings { get; } = [];

        public Task<bool> ContainsDataAsync() => Task.FromResult(containsData);

        public Task SeedAsync(GeneratedData data, bool clearExistingData)
        {
            SeededData = data;
            ClearedExistingData = clearExistingData;
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<(int Id, string Text)>> GetTextsWithoutEmbeddingsAsync(EmbeddedTable table) =>
            Task.FromResult<IReadOnlyList<(int, string)>>(NotesWithoutEmbeddings);

        public List<string> TablesLoaded { get; } = [];

        public async Task LoadMissingTextAsync(EmbeddedTable table, Func<string, int> countTokens)
        {
            TablesLoaded.Add(table.Table);
            await table.LoadMissingText!(null!, countTokens);
        }

        public Task SaveEmbeddingAsync(EmbeddedTable table, int kycNoteId, float[] embedding)
        {
            SavedEmbeddings.Add(kycNoteId);
            return Task.CompletedTask;
        }
    }
}
