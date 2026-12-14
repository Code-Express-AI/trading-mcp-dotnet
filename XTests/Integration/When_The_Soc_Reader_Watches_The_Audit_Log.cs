using Microsoft.Data.SqlClient;

namespace XTests.Integration;

// soc_reader, the monitoring tool's user (05_soc.sql), reads what the soc schema shows and nothing else.
// When_Reader_Permissions_Are_Listed checks it can never write. mcp_reader, the account being watched, can't see
// the soc schema at all.
[Trait("Category", "Integration")]
public class When_The_Soc_Reader_Watches_The_Audit_Log
{
    private const int PermissionDenied = 229;

    // A caller name no other test uses, so the test finds only its own calls. Compliance sees every client.
    private readonly string _caller = $"soc-{Guid.NewGuid():N}"[..20];

    private static string SocReader => IntegrationDatabase.SocReaderConnectionString
        ?? throw new InvalidOperationException("Add SOC_READER_PASSWORD to .env (see .env.example), then run: docker compose run --rm db-init");

    private static async Task<SqlException> RunAsync(string sql, string connectionString) =>
        await Assert.ThrowsAsync<SqlException>(() => IntegrationDatabase.ExecuteAsync(sql, connectionString));

    [IntegrationFact]
    public async Task it_should_count_the_clients_each_caller_read()
    {
        var accounts = await IntegrationDatabase.RepositoryFor(_caller, role: "Compliance").FindAccounts("Thompson", null, default);

        await using var connection = new SqlConnection(SocReader);
        await connection.OpenAsync();
        await using var command = new SqlCommand("""
            SELECT ClientsRead FROM soc.ClientsReadPerCaller(DATEADD(MINUTE, -5, SYSUTCDATETIME()), DATEADD(MINUTE, 1, SYSUTCDATETIME()))
            WHERE  CallerKey = @CallerKey
            """, connection);
        command.Parameters.AddWithValue("@CallerKey", _caller);

        Assert.Equal(accounts.Select(a => a.ClientName).Distinct().Count(), (int)(await command.ExecuteScalarAsync())!);
    }

    [IntegrationFact]
    public async Task it_should_read_the_tool_calls()
    {
        await IntegrationDatabase.ExecuteAsync("SELECT TOP 1 * FROM soc.ToolCalls", SocReader);
    }

    [IntegrationFact]
    public async Task it_should_refuse_the_soc_reader_the_audit_tables()
    {
        Assert.Equal(PermissionDenied, (await RunAsync("SELECT TOP 1 * FROM trading.AuditLog", SocReader)).Number);
        Assert.Equal(PermissionDenied, (await RunAsync("SELECT TOP 1 * FROM trading.AuditLogClient", SocReader)).Number);
    }

    [IntegrationFact]
    public async Task it_should_refuse_the_soc_reader_the_mcp_procedures()
    {
        Assert.Equal(PermissionDenied, (await RunAsync("EXEC mcp.GetDatasetInfo", SocReader)).Number);
    }

    // The account being watched can't see the watcher.
    [IntegrationFact]
    public async Task it_should_refuse_the_mcp_reader_the_soc_schema()
    {
        Assert.Equal(PermissionDenied, (await RunAsync("SELECT TOP 1 * FROM soc.ToolCalls", IntegrationDatabase.ReaderConnectionString)).Number);
    }
}
