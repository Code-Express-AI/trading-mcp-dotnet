using TradingMcp;

namespace XTests.McpServer;

public class When_Startup_Database_Errors_Are_Described
{
    private const string ConnectionString = "Server=localhost,1433;Database=TradingDemo;User ID=mcp_reader;Password=x";

    private static string Describe(int errorNumber, bool isLocal = true) =>
        StartupDatabaseCheck.Describe(errorNumber, "Original SQL Server message.", ConnectionString, isLocal);

    [Fact]
    public void it_should_point_at_the_reader_password_when_the_login_fails()
    {
        Assert.Equal(
            "SQL Server rejected the login for 'mcp_reader'. Check the password matches MCP_READER_PASSWORD in your .env file.",
            Describe(18456));
    }

    [Theory]
    [InlineData(4060)]
    [InlineData(2812)]
    [InlineData(229)]
    public void it_should_suggest_db_init_when_the_database_or_procedures_are_missing(int errorNumber)
    {
        Assert.EndsWith("Run: docker compose run --rm db-init", Describe(errorNumber));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10061)]
    public void it_should_suggest_checking_the_container_when_it_cannot_connect(int errorNumber)
    {
        Assert.Equal(
            "Couldn't connect to SQL Server at localhost,1433. Check the container is running: docker compose ps",
            Describe(errorNumber));
    }

    [Fact]
    public void it_should_fall_back_to_the_original_message()
    {
        Assert.Equal("Original SQL Server message.", Describe(1205));
    }

    [Fact]
    public void it_should_point_at_the_connection_string_password_when_the_login_fails_outside_development()
    {
        Assert.Equal(
            "SQL Server rejected the login for 'mcp_reader'. Check the password in the Trading connection string matches the one mcp_reader was created with.",
            Describe(18456, isLocal: false));
    }

    [Theory]
    [InlineData(18456)]
    [InlineData(4060)]
    [InlineData(2812)]
    [InlineData(229)]
    [InlineData(0)]
    [InlineData(10061)]
    public void it_should_not_mention_the_local_setup_outside_development(int errorNumber)
    {
        var description = Describe(errorNumber, isLocal: false);

        Assert.DoesNotContain(".env", description);
        Assert.DoesNotContain("docker", description);
    }

    private const string ManagedIdentityConnectionString =
        "Server=tcp:example.database.windows.net,1433;Database=TradingDemo;Authentication=Active Directory Managed Identity";

    [Fact]
    public void it_should_point_at_the_azure_script_when_the_managed_identity_is_rejected()
    {
        Assert.Equal(
            "SQL Server rejected the login for the app's managed identity. Check the database has a user for it: run sql/06_azure.sql with MCP_APP_IDENTITY set to the App Service name.",
            StartupDatabaseCheck.Describe(18456, "Original SQL Server message.", ManagedIdentityConnectionString, isLocal: false));
    }

    [Fact]
    public void it_should_name_the_managed_identity_when_it_cannot_run_the_procedures()
    {
        Assert.StartsWith(
            "The app's managed identity isn't allowed",
            StartupDatabaseCheck.Describe(229, "Original SQL Server message.", ManagedIdentityConnectionString, isLocal: false));
    }

    [Fact]
    public void it_should_suggest_the_sql_scripts_when_the_procedures_are_missing_outside_development()
    {
        Assert.EndsWith("Run the scripts in the sql folder against the database, in order.", Describe(2812, isLocal: false));
    }
}
