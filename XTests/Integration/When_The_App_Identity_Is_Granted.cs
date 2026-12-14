using Microsoft.Data.SqlClient;

namespace XTests.Integration;

// On Azure the server connects as its managed identity, and 06_azure.sql gives that user mcp_reader's rights by
// copying them. This fails if a grant is added for one and not the other. Entra users can't exist in the Docker SQL
// Server, so the test creates the user WITHOUT LOGIN instead, in a throwaway database built from the real scripts.
[Trait("Category", "Integration")]
public class When_The_App_Identity_Is_Granted : IAsyncLifetime
{
    private const string AppIdentity = "trading-mcp-app";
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
        await IntegrationDatabase.RunScriptAsync("05_soc.sql", admin,
            script => script.Replace("$(SOC_READER_PASSWORD)", ""));
        await IntegrationDatabase.RunScriptAsync("06_azure.sql", admin,
            script => script.Replace("FROM EXTERNAL PROVIDER", "WITHOUT LOGIN").Replace("$(MCP_APP_IDENTITY)", AppIdentity));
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

    [IntegrationFact]
    public async Task it_should_give_the_app_identity_exactly_what_mcp_reader_has()
    {
        var reader = await When_Reader_Permissions_Are_Listed.ListExplicitPermissionsAsync("mcp_reader", _database);
        var app = await When_Reader_Permissions_Are_Listed.ListExplicitPermissionsAsync(AppIdentity, _database);

        var appAsReader = app.Select(line => line.Replace(AppIdentity, "mcp_reader")).Order(StringComparer.Ordinal);
        Assert.Equal(reader, appAsReader);
    }
}
