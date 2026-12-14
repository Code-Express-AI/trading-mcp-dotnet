using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;

namespace TradingMcp;

// Runs one stored procedure at startup, so a wrong password or a missing database shows up in the console
// (or the App Service log) straight away instead of as a failed tool call in the chat. It only warns: the
// server still starts. In Development the advice is for the local Docker setup; elsewhere it names the setting.
internal static class StartupDatabaseCheck
{
    public static async Task RunAsync(WebApplication application)
    {
        var connectionString = application.Configuration.GetConnectionString("Trading")!;
        try
        {
            await using var connection = new SqlConnection(connectionString);
            await connection.ExecuteAsync("mcp.GetDatasetInfo", commandType: CommandType.StoredProcedure);
            application.Logger.LogInformation("Database check passed.");
        }
        catch (SqlException exception)
        {
            application.Logger.LogWarning(
                "Database check failed. {Problem} The server will start, but tool calls will fail until this is fixed.",
                Describe(exception.Number, exception.Message, connectionString, application.Environment.IsDevelopment()));
        }
    }

    internal static string Describe(int errorNumber, string errorMessage, string connectionString, bool isLocal)
    {
        var connection = new SqlConnectionStringBuilder(connectionString);
        const string runScripts = "Run the scripts in the sql folder against the database, in order.";

        // On Azure the server can connect as its App Service's managed identity: no user name, no password.
        var isManagedIdentity = connection.Authentication == SqlAuthenticationMethod.ActiveDirectoryManagedIdentity;
        var user = isManagedIdentity ? "The app's managed identity" : $"'{connection.UserID}'";
        return errorNumber switch
        {
            18456 when isManagedIdentity => "SQL Server rejected the login for the app's managed identity. " +
                "Check the database has a user for it: run sql/06_azure.sql with MCP_APP_IDENTITY set to the App Service name.",
            18456 => $"SQL Server rejected the login for '{connection.UserID}'. " + (isLocal
                ? "Check the password matches MCP_READER_PASSWORD in your .env file."
                : "Check the password in the Trading connection string matches the one mcp_reader was created with."),
            4060 => $"The database '{connection.InitialCatalog}' doesn't exist. " + (isLocal
                ? "Run: docker compose run --rm db-init"
                : "Check the database name in the Trading connection string."),
            2812 => "The mcp stored procedures don't exist. " + (isLocal ? "Run: docker compose run --rm db-init" : runScripts),
            229 => $"{user} isn't allowed to run the mcp stored procedures. " +
                   (isLocal ? "Run: docker compose run --rm db-init" : runScripts),
            // 0 is how macOS and Linux report a failed connection; the others are the Windows equivalents.
            0 or -2 or 2 or 53 or 258 or 10060 or 10061 or 11001 => $"Couldn't connect to SQL Server at {connection.DataSource}. " + (isLocal
                ? "Check the container is running: docker compose ps"
                : "Check the server name in the Trading connection string."),
            _ => errorMessage
        };
    }
}
