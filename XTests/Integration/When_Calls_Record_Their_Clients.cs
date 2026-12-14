using TradingMcp.Tools;

namespace XTests.Integration;

// A read procedure that returns client data records whose, in trading.AuditLogClient, before it returns any rows.
// So "who looked at this client?" has an answer.
[Trait("Category", "Integration")]
public class When_Calls_Record_Their_Clients
{
    // A caller name no other test uses, so each test finds only its own calls. Compliance sees every client.
    private readonly string _caller = $"audit-{Guid.NewGuid():N}"[..20];

    private Task<int> CountRecordedClientsAsync(string procedure) => IntegrationDatabase.QueryScalarAsync<int>($"""
        SELECT COUNT(*)
        FROM   trading.AuditLog a
        JOIN   trading.AuditLogClient ac ON ac.AuditId = a.AuditId
        WHERE  a.Source = N'procedure' AND a.ToolName = N'{procedure}' AND a.CallerKey = N'{_caller}'
        """);

    private Task<string> RecordedClientNamesAsync(string procedure) => IntegrationDatabase.QueryScalarAsync<string>($"""
        SELECT ISNULL(STRING_AGG(c.FullName, N'|') WITHIN GROUP (ORDER BY c.FullName), N'')
        FROM   trading.AuditLog a
        JOIN   trading.AuditLogClient ac ON ac.AuditId = a.AuditId
        JOIN   trading.Client c ON c.ClientId = ac.ClientId
        WHERE  a.Source = N'procedure' AND a.ToolName = N'{procedure}' AND a.CallerKey = N'{_caller}'
        """);

    [IntegrationFact]
    public async Task it_should_record_each_client_whose_accounts_were_found()
    {
        var accounts = await IntegrationDatabase.RepositoryFor(_caller, role: "Compliance").FindAccounts("Thompson", null, default);

        var returned = string.Join('|', accounts.Select(a => a.ClientName).Distinct().Order(StringComparer.Ordinal));
        Assert.NotEmpty(accounts);
        Assert.Equal(returned, await RecordedClientNamesAsync("mcp.FindAccounts"));
    }

    [IntegrationFact]
    public async Task it_should_record_the_client_whose_account_was_asked_about()
    {
        var repository = IntegrationDatabase.RepositoryFor(_caller, role: "Compliance");
        var account = (await repository.FindAccounts("Giovanny Thompson", null, default))[0];

        await repository.GetPositions(account.AccountKey, default);

        Assert.Equal(account.ClientName, await RecordedClientNamesAsync("mcp.GetPositions"));
    }

    [IntegrationFact]
    public async Task it_should_record_no_client_for_an_unknown_account()
    {
        await Assert.ThrowsAsync<ToolArgumentException>(() =>
            IntegrationDatabase.RepositoryFor(_caller, role: "Compliance").GetPositions(Guid.NewGuid(), default));

        Assert.Equal(0, await CountRecordedClientsAsync("mcp.GetPositions"));
    }

    // With implicit transactions on, the procedure's own SELECTs open a transaction. Rolling it back must not remove
    // the clients, which were already committed.
    [IntegrationFact]
    public async Task it_should_keep_the_clients_when_an_implicit_transaction_is_rolled_back()
    {
        await IntegrationDatabase.ExecuteAsync($"""
            EXEC sys.sp_set_session_context @key = N'caller_key', @value = N'{_caller}';
            EXEC sys.sp_set_session_context @key = N'role', @value = N'Compliance';
            SET IMPLICIT_TRANSACTIONS ON;
            EXEC mcp.FindAccounts @Name = N'Thompson';
            IF @@TRANCOUNT > 0 ROLLBACK;
            """, IntegrationDatabase.ReaderConnectionString);

        Assert.True(await CountRecordedClientsAsync("mcp.FindAccounts") >= 2);
    }
}
