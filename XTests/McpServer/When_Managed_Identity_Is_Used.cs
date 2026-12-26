using Microsoft.Data.SqlClient;

namespace XTests.McpServer;

// On Azure the server signs in to the database with its managed identity. SqlClient only knows how with the
// Microsoft.Data.SqlClient.Extensions.Azure package, and without it the server fails only once it's on Azure.
public class When_Managed_Identity_Is_Used
{
    [Fact]
    public void it_should_have_a_provider_for_the_sign_in()
    {
        Assert.NotNull(SqlAuthenticationProvider.GetProvider(SqlAuthenticationMethod.ActiveDirectoryManagedIdentity));
    }
}
