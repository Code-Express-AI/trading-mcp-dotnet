using TradingDataGenerator.Generation;
using TradingDataGenerator.Models;

namespace XTests.DataGenerator;

public class When_Caller_Clients_Are_Generated
{
    private static Client ClientCalled(int id, string fullName) => new(id, fullName, "x@example.com", "Ireland", "Balanced", new DateTime(2024, 1, 1));

    private static readonly Client[] Clients =
    [
        ClientCalled(1, "Einar Bernier"),   // copilot's quarter
        ClientCalled(2, "Milan Bernier"),   // claude's quarter
        ClientCalled(3, "Ann Lee"),         // inspector's quarter
        ClientCalled(4, "Bo Kim"),          // the shared quarter
        ClientCalled(53, "Tessie Thompson"), // copilot's quarter by number, but the example clients are shared
        new(8, "Nils Penguin", "x@example.com", "Antarctica", "Growth", new DateTime(2024, 1, 1)) // shared quarter, but behind the barrier
    ];

    private static int[] ClientsOf(string callerKey) =>
        [.. CallerClientGenerator.Generate(Clients).Where(row => row.CallerKey == callerKey).Select(row => row.ClientId)];

    // Compliance sees every client through its role, so no caller gets rows for all of them.
    [Fact]
    public void it_should_give_rows_only_to_the_three_trader_tokens()
    {
        Assert.Equal(["claude", "copilot", "inspector"], CallerClientGenerator.Generate(Clients).Select(row => row.CallerKey).Distinct().Order());
    }

    [Fact]
    public void it_should_keep_the_clients_in_antarctica_from_every_trader()
    {
        Assert.DoesNotContain(CallerClientGenerator.Generate(Clients), row => row.ClientId == 8);
    }

    [Fact]
    public void it_should_give_each_named_token_its_own_quarter_plus_the_shared_one_and_the_example_clients()
    {
        Assert.Equal([1, 4, 53], ClientsOf("copilot"));
        Assert.Equal([2, 4, 53], ClientsOf("claude"));
        Assert.Equal([3, 4, 53], ClientsOf("inspector"));
    }
}
