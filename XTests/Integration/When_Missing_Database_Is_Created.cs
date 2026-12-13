using Microsoft.Data.SqlClient;
using TradingDataGenerator;
using TradingDataGenerator.Database;

namespace XTests.Integration;

// The quick start has no db-init step: the data generator creates the database from the sql scripts if it's missing.
// Uses its own throwaway database, so TradingDemo is left alone.
[Trait("Category", "Integration")]
public class When_Missing_Database_Is_Created : IAsyncDisposable
{
    private readonly string _database = $"TradingCreate_{Guid.NewGuid():N}";

    private LocalDatabase Local => new(Path.Combine(IntegrationDatabase.RepositoryRootPath, "sql"), IntegrationDatabase.ReaderPassword);

    [IntegrationFact]
    public async Task it_should_create_it_from_the_scripts_so_mcp_reader_can_call_the_procedures()
    {
        var created = await DatabaseCreator.CreateIfMissingAsync(IntegrationDatabase.AdminConnectionString(_database), Local, TextWriter.Null);

        Assert.True(created);
        var info = await IntegrationDatabase.RepositoryFor("local", IntegrationDatabase.ReaderConnectionStringFor(_database)).GetDatasetInfo(default);
        Assert.Equal(0, info.Single().Accounts);
    }

    [IntegrationFact]
    public async Task it_should_leave_an_existing_database_alone()
    {
        await DatabaseCreator.CreateIfMissingAsync(IntegrationDatabase.AdminConnectionString(_database), Local, TextWriter.Null);

        Assert.False(await DatabaseCreator.CreateIfMissingAsync(IntegrationDatabase.AdminConnectionString(_database), Local, TextWriter.Null));
    }

    public async ValueTask DisposeAsync()
    {
        if (IntegrationDatabase.SkipReason is not null)
        {
            return;
        }

        SqlConnection.ClearAllPools();
        await IntegrationDatabase.ExecuteAsync(
            $"IF DB_ID(N'{_database}') IS NOT NULL BEGIN ALTER DATABASE [{_database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_database}]; END",
            IntegrationDatabase.AdminConnectionString("master"));
    }
}
