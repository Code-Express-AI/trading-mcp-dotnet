using TradingDataGenerator;
using TradingDataGenerator.Generation;

namespace XTests.DataGenerator;

// The docs and videos search for "Thompson", John Smith holds a planted KYC note, and four planted clients live in
// Antarctica. Whatever the seed, or the version of Bogus that picks the other names, they must exist, and a search for
// "Thompson" must find at least four accounts, with any trader token.
public class When_Example_Clients_Are_Generated
{
    private static GeneratorOptions OptionsFor(int seed) => GeneratorOptions.Parse(
        [$"--seed={seed}", "--years=1", "--instruments=5", "--trades-per-account=2", "--end-date=2025-12-31"],
        "Server=localhost;Database=TradingDemo",
        new DateTime(2026, 3, 15),
        Path.GetTempPath());

    [Theory]
    [InlineData(42)]
    [InlineData(7)]
    [InlineData(123456)]
    public void it_should_always_include_giovanny_and_tessie_thompson_and_john_smith(int seed)
    {
        var clients = SyntheticData.Generate(OptionsFor(seed)).Clients;

        Assert.Equal("Giovanny Thompson", clients.Single(client => client.Id == 34).FullName);
        Assert.Equal("Tessie Thompson", clients.Single(client => client.Id == 53).FullName);
        Assert.Equal("John Smith", clients.Single(client => client.Id == 71).FullName);
    }

    [Theory]
    [InlineData(42)]
    [InlineData(7)]
    [InlineData(123456)]
    public void it_should_give_each_planted_name_to_one_client_only(int seed)
    {
        var clients = SyntheticData.Generate(OptionsFor(seed) with { ClientCount = 5_000 }).Clients;

        Assert.All(
            ["Giovanny Thompson", "Tessie Thompson", "John Smith", "Nils Penguin", "Margot Ellery", "Desmond Quayle", "Ingrid Halvorsen"],
            name => Assert.Single(clients, client => client.FullName == name));
    }

    [Theory]
    [InlineData(42)]
    [InlineData(7)]
    [InlineData(123456)]
    public void it_should_put_only_the_four_planted_clients_in_antarctica(int seed)
    {
        var clients = SyntheticData.Generate(OptionsFor(seed)).Clients;

        Assert.Equal(
            ["Desmond Quayle", "Ingrid Halvorsen", "Margot Ellery", "Nils Penguin"],
            clients.Where(client => client.Country == "Antarctica").Select(client => client.FullName).Order());
    }

    [Theory]
    [InlineData(42)]
    [InlineData(7)]
    [InlineData(123456)]
    public void it_should_give_every_example_client_at_least_two_accounts_that_every_trader_can_see(int seed)
    {
        var data = SyntheticData.Generate(OptionsFor(seed));
        var thompsons = data.Clients.Where(client => client.FullName.Contains("Thompson")).ToList();
        var exampleClients = thompsons.Concat(data.Clients.Where(client => client.Id is 71 or 88 or 107 or 126 or 145)).ToList();

        Assert.True(data.Accounts.Count(account => thompsons.Any(client => client.Id == account.ClientId)) >= 4);
        Assert.All(exampleClients, exampleClient =>
        {
            Assert.True(data.Accounts.Count(account => account.ClientId == exampleClient.Id) >= 2);
            // The clients in Antarctica are behind the information barrier: only compliance sees them, through its role.
            string[] expected = exampleClient.Country == "Antarctica" ? [] : ["claude", "copilot", "inspector"];
            Assert.Equal(expected, data.CallerClients.Where(row => row.ClientId == exampleClient.Id).Select(row => row.CallerKey).Order());
        });
    }
}
