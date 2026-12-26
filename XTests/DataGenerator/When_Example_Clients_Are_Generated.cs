using TradingDataGenerator;
using TradingDataGenerator.Generation;

namespace XTests.DataGenerator;

// The docs and videos search for "Thompson", John Smith gets a poisoned KYC note in the prompt-injection demo, and four planted clients live in
// Antarctica. Whatever the seed, or the version of Bogus that picks the other names, they must exist, and everything
// about them must be the same whatever the seed and whatever day the data is loaded, so answers match the video.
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
    public void it_should_give_every_example_client_two_accounts_that_every_trader_can_see(int seed)
    {
        var data = SyntheticData.Generate(OptionsFor(seed));
        var thompsons = data.Clients.Where(client => client.FullName.Contains("Thompson")).ToList();
        var exampleClients = thompsons.Concat(data.Clients.Where(client => client.Id is 71 or 88 or 107 or 126 or 145)).ToList();

        Assert.Equal(["Giovanny Thompson", "Tessie Thompson"], thompsons.Select(client => client.FullName));
        Assert.All(exampleClients, exampleClient =>
        {
            Assert.Equal(2, data.Accounts.Count(account => account.ClientId == exampleClient.Id));
            // The clients in Antarctica are behind the information barrier: only compliance sees them, through its role.
            string[] expected = exampleClient.Country == "Antarctica" ? [] : ["claude", "copilot", "inspector"];
            Assert.Equal(expected, data.CallerClients.Where(row => row.ClientId == exampleClient.Id).Select(row => row.CallerKey).Order());
        });
    }

    // A week of load dates, a month end and another year, with different seeds. Only the dates may differ.
    [Theory]
    [InlineData(42, "2026-12-19")]
    [InlineData(42, "2026-12-20")]
    [InlineData(42, "2026-12-21")]
    [InlineData(42, "2026-12-22")]
    [InlineData(42, "2026-12-23")]
    [InlineData(42, "2026-12-24")]
    [InlineData(42, "2027-02-28")]
    [InlineData(42, "2028-07-12")]
    [InlineData(7, "2026-12-25")]
    [InlineData(123456, "2027-03-03")]
    public void it_should_give_them_the_same_data_whatever_the_seed_and_the_load_date(int seed, string endDate) =>
        Assert.Equal(Describe(42, "2026-12-25"), Describe(seed, endDate));

    // Everything about the example clients except the dates, which count back from the end of the data.
    private static List<string> Describe(int seed, string endDate)
    {
        var data = SyntheticData.Generate(GeneratorOptions.Parse(
            [$"--seed={seed}", $"--end-date={endDate}", "--trades-per-account=2"], "Server=localhost;Database=TradingDemo", new DateTime(2030, 1, 1), Path.GetTempPath()));
        var clients = data.Clients.Where(ExampleClients.Contains).ToList();
        var accounts = data.Accounts.Where(account => clients.Any(client => client.Id == account.ClientId)).ToDictionary(account => account.Id);
        var trades = data.Trades.Where(trade => accounts.ContainsKey(trade.AccountId)).ToList();
        var held = trades.Select(trade => trade.InstrumentId).ToHashSet();
        var instruments = data.Instruments.Where(instrument => held.Contains(instrument.Id)).ToDictionary(instrument => instrument.Id);
        var days = data.InstrumentPrices.Select(price => price.PriceDate).Distinct().OrderDescending().Select((day, index) => (day, index)).ToDictionary(x => x.day, x => x.index);

        Assert.Equal(7, clients.Count);
        return
        [
            .. clients.Select(client => $"{client.Id} {client.FullName} {client.Email} {client.Country} {client.RiskProfile}"),
            .. accounts.Values.Select(account => $"{account.ClientId} {account.AccountNumber} {account.AccountType} {account.BaseCurrency}"),
            .. trades.Select(trade => $"{accounts[trade.AccountId].AccountNumber} {days[trade.Timestamp.Date]} {trade.Side} {trade.Quantity} {instruments[trade.InstrumentId].Ticker} {trade.Price} {trade.Fees} {trade.Status}").Order(),
            .. instruments.Values.Select(instrument => $"{instrument.Id} {instrument.Ticker} {instrument.Name} {instrument.Sector} {instrument.Currency}"),
            // The last 700 trading days: the shortest three years here still have more.
            .. data.InstrumentPrices.Where(price => held.Contains(price.InstrumentId) && days[price.PriceDate] < 700)
                .Select(price => $"{price.InstrumentId} {days[price.PriceDate]} {price.Open} {price.High} {price.Low} {price.Close} {price.Volume}").Order(),
            .. data.KycNotes.Where(note => clients.Any(client => client.Id == note.ClientId)).Select(note => $"{note.ClientId} {note.Author} {note.Note}").Order()
        ];
    }
}
