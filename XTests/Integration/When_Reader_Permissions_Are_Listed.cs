using Microsoft.Data.SqlClient;

namespace XTests.Integration;

// A snapshot of everything mcp_reader and soc_reader may do. The bypass tests check the mistakes we thought of; this
// one fails on any grant, deny or role membership that the scripts in sql/ don't make. Adding a tool means adding its
// GRANT EXECUTE line here too.
[Trait("Category", "Integration")]
public class When_Reader_Permissions_Are_Listed
{
    [IntegrationFact]
    public async Task it_should_hold_only_the_permissions_the_scripts_grant()
    {
        string[] expected =
        [
            "mcp_reader DENY ALTER SCHEMA::trading",
            "mcp_reader DENY DELETE SCHEMA::trading",
            "mcp_reader DENY INSERT SCHEMA::trading",
            "mcp_reader DENY SELECT SCHEMA::soc",   // the account being watched can't see the watcher (05_soc.sql)
            "mcp_reader DENY SELECT SCHEMA::trading",
            "mcp_reader DENY UPDATE SCHEMA::trading",
            "mcp_reader GRANT CONNECT",
            "mcp_reader GRANT EXECUTE mcp.FindClients",
            "mcp_reader GRANT EXECUTE mcp.GetAccounts",
            "mcp_reader GRANT EXECUTE mcp.GetClientPositions",
            "mcp_reader GRANT EXECUTE mcp.GetDatasetInfo",
            "mcp_reader GRANT EXECUTE mcp.GetPortfolioSummary",
            "mcp_reader GRANT EXECUTE mcp.GetPositions",
            "mcp_reader GRANT EXECUTE mcp.GetPriceHistory",
            "mcp_reader GRANT EXECUTE mcp.GetTopMovers",
            "mcp_reader GRANT EXECUTE mcp.ListTrades",
            "mcp_reader GRANT EXECUTE mcp.SearchAnalystReports",
            "mcp_reader GRANT EXECUTE mcp.SearchInstruments",
            "mcp_reader GRANT EXECUTE mcp.SearchKycNotes",
            "mcp_reader GRANT EXECUTE mcp.WriteAudit",
            // Every user is in public, so a grant to public is a grant to mcp_reader. These two are SQL Server's defaults.
            "public GRANT VIEW ANY COLUMN ENCRYPTION KEY DEFINITION",
            "public GRANT VIEW ANY COLUMN MASTER KEY DEFINITION"
        ];

        Assert.Equal(expected, await ListExplicitPermissionsAsync("mcp_reader"));
    }

    // The monitoring tool's user reads the soc views and nothing else, and can never write (05_soc.sql).
    [IntegrationFact]
    public async Task it_should_give_the_soc_reader_only_the_soc_objects()
    {
        string[] expected =
        [
            "public GRANT VIEW ANY COLUMN ENCRYPTION KEY DEFINITION",
            "public GRANT VIEW ANY COLUMN MASTER KEY DEFINITION",
            "soc_reader DENY ALTER",
            "soc_reader DENY DELETE",
            "soc_reader DENY EXECUTE",
            "soc_reader DENY INSERT",
            "soc_reader DENY REFERENCES",
            "soc_reader DENY SELECT SCHEMA::dbo",
            "soc_reader DENY SELECT SCHEMA::mcp",
            "soc_reader DENY SELECT SCHEMA::trading",
            "soc_reader DENY UPDATE",
            "soc_reader DENY VIEW DEFINITION",
            "soc_reader GRANT CONNECT",
            "soc_reader GRANT SELECT soc.ClientsReadPerCaller",
            "soc_reader GRANT SELECT soc.ToolCalls"
        ];

        Assert.Equal(expected, await ListExplicitPermissionsAsync("soc_reader"));
    }

    // What soc_reader can actually do, however it got the right: connect, and read the two soc objects.
    [IntegrationFact]
    public async Task it_should_let_the_soc_reader_do_nothing_but_read_the_soc_objects()
    {
        string[] expected =
        [
            "DATABASE CONNECT",
            "DATABASE VIEW ANY COLUMN ENCRYPTION KEY DEFINITION",
            "DATABASE VIEW ANY COLUMN MASTER KEY DEFINITION",
            "soc.ClientsReadPerCaller SELECT",
            "soc.ToolCalls SELECT"
        ];

        var actual = await ReadRowsAsync(
            """
            SELECT 'DATABASE', permission_name FROM sys.fn_my_permissions(NULL, 'DATABASE')
            UNION ALL SELECT 'SCHEMA::soc', permission_name FROM sys.fn_my_permissions('soc', 'SCHEMA')
            UNION ALL SELECT 'SCHEMA::mcp', permission_name FROM sys.fn_my_permissions('mcp', 'SCHEMA')
            UNION ALL SELECT 'SCHEMA::trading', permission_name FROM sys.fn_my_permissions('trading', 'SCHEMA')
            UNION ALL SELECT 'soc.ToolCalls', permission_name FROM sys.fn_my_permissions('soc.ToolCalls', 'OBJECT') WHERE subentity_name = ''
            UNION ALL SELECT 'soc.ClientsReadPerCaller', permission_name FROM sys.fn_my_permissions('soc.ClientsReadPerCaller', 'OBJECT') WHERE subentity_name = '';
            """,
            IntegrationDatabase.SocReaderConnectionString
                ?? throw new InvalidOperationException("Add SOC_READER_PASSWORD to .env (see .env.example), then run: docker compose run --rm db-init"),
            row => $"{row.GetString(0)} {row.GetString(1)}");

        Assert.Equal(expected, actual);
    }

    // What mcp_reader can actually do, however it got the right: directly, through a role or through public.
    // A DENY doesn't stop db_owner, so this catches what the list above can't: a role membership's effect.
    [IntegrationFact]
    public async Task it_should_gain_nothing_more_through_roles()
    {
        string[] expected =
        [
            "DATABASE CONNECT",
            "DATABASE VIEW ANY COLUMN ENCRYPTION KEY DEFINITION",
            "DATABASE VIEW ANY COLUMN MASTER KEY DEFINITION"
        ];

        var actual = await ReadRowsAsync(
            """
            SELECT 'DATABASE', permission_name FROM sys.fn_my_permissions(NULL, 'DATABASE')
            UNION ALL SELECT 'SCHEMA::mcp', permission_name FROM sys.fn_my_permissions('mcp', 'SCHEMA')
            UNION ALL SELECT 'SCHEMA::trading', permission_name FROM sys.fn_my_permissions('trading', 'SCHEMA');
            """,
            IntegrationDatabase.ReaderConnectionString,
            row => $"{row.GetString(0)} {row.GetString(1)}");

        Assert.Equal(expected, actual);
    }

    // The columns are formatted in C#: in this contained database, catalog names and string literals have
    // different collations, so joining them in SQL fails.
    internal static async Task<string[]> ListExplicitPermissionsAsync(string user, string? database = null)
    {
        var admin = IntegrationDatabase.AdminConnectionString(database);

        var permissions = await ReadRowsAsync(
            """
            SELECT USER_NAME(grantee_principal_id), state_desc, permission_name, class_desc,
                   SCHEMA_NAME(major_id), OBJECT_SCHEMA_NAME(major_id), OBJECT_NAME(major_id), major_id
            FROM sys.database_permissions
            WHERE grantee_principal_id IN (USER_ID(@User), USER_ID('public'))
              -- public's SELECT on the system views is SQL Server's own and differs between versions.
              AND NOT (grantee_principal_id = USER_ID('public') AND class_desc = 'OBJECT_OR_COLUMN'
                       AND OBJECT_SCHEMA_NAME(major_id) = 'sys');
            """,
            admin,
            row => $"{row.GetString(0)} {row.GetString(1)} {row.GetString(2)}" + row.GetString(3) switch
            {
                "DATABASE" => "",
                "SCHEMA" => $" SCHEMA::{row.GetString(4)}",
                "OBJECT_OR_COLUMN" => $" {row.GetString(5)}.{row.GetString(6)}",
                var other => $" {other} {row.GetInt32(7)}"
            },
            user);

        var roles = await ReadRowsAsync(
            """
            SELECT USER_NAME(role_principal_id)
            FROM sys.database_role_members
            WHERE member_principal_id = USER_ID(@User);
            """,
            admin,
            row => $"{user} MEMBER OF {row.GetString(0)}",
            user);

        return [.. permissions.Concat(roles).Order(StringComparer.Ordinal)];
    }

    private static async Task<string[]> ReadRowsAsync(
        string sql, string connectionString, Func<SqlDataReader, string> format, string? user = null)
    {
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        if (user is not null)
        {
            command.Parameters.AddWithValue("@User", user);
        }
        await using var reader = await command.ExecuteReaderAsync();

        var rows = new List<string>();
        while (await reader.ReadAsync())
        {
            rows.Add(format(reader));
        }

        return [.. rows.Order(StringComparer.Ordinal)];
    }
}
