using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace TradingDataGenerator.Database;

// For the local Docker setup only: if the database doesn't exist yet, creates it by running the scripts in the sql
// folder, 00 to 05, exactly as docker compose run --rm db-init does. So the quick start needs no db-init step.
// An existing database is left alone; db-init updates one.
internal static partial class DatabaseCreator
{
    private static readonly string[] Scripts =
        ["01_schema.sql", "02_security.sql", "03_procedures.sql", "04_added_tables.sql", "05_soc.sql"];

    public static async Task<bool> CreateIfMissingAsync(string connectionString, LocalDatabase local, TextWriter output)
    {
        var database = new SqlConnectionStringBuilder(connectionString).InitialCatalog;
        var master = new SqlConnectionStringBuilder(connectionString) { InitialCatalog = "master" }.ConnectionString;
        if (await DatabaseExistsAsync(master, database))
        {
            return false;
        }

        if (local.ReaderPassword is null)
        {
            throw new InvalidOptionsException(
                "Your .env file doesn't set MCP_READER_PASSWORD, which the database needs. Copy the line from .env.example.");
        }

        await output.WriteLineAsync($"Creating the database '{database}'...");
        await RunScriptAsync(master, Path.Combine(local.SqlDirectory, "00_create_database.sql"),
            script => script.Replace("TradingDemo", database));
        foreach (var script in Scripts)
        {
            await output.WriteLineAsync($"Running {script}...");
            await RunScriptAsync(connectionString, Path.Combine(local.SqlDirectory, script),
                text => text.Replace("$(MCP_READER_PASSWORD)", local.ReaderPassword)
                            .Replace("$(SOC_READER_PASSWORD)", local.SocReaderPassword ?? ""));
        }

        return true;
    }

    private static async Task<bool> DatabaseExistsAsync(string master, string database)
    {
        await using var connection = new SqlConnection(master);
        await connection.OpenAsync();
        await using var command = new SqlCommand("SELECT COUNT(*) FROM sys.databases WHERE name = @Name", connection);
        command.Parameters.AddWithValue("@Name", database);
        return (int)(await command.ExecuteScalarAsync())! > 0;
    }

    // GO isn't T-SQL: it's how sqlcmd marks the end of a batch, so the script is split on it.
    private static async Task RunScriptAsync(string connectionString, string path, Func<string, string> edit)
    {
        var script = edit(await File.ReadAllTextAsync(path));
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        foreach (var batch in GoLines().Split(script).Where(batch => !string.IsNullOrWhiteSpace(batch)))
        {
            await using var command = new SqlCommand(batch, connection) { CommandTimeout = 120 };
            await command.ExecuteNonQueryAsync();
        }
    }

    [GeneratedRegex(@"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex GoLines();
}
