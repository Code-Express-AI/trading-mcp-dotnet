using TradingDataGenerator.Models;

namespace TradingDataGenerator.Generation;

internal sealed record ExampleClient(
    string FirstName, string LastName, string Country, string RiskProfile, int JoinedDaysBeforeData, ExampleAccount[] Accounts)
{
    public string FullName => $"{FirstName} {LastName}";
}

internal sealed record ExampleAccount(string Number, string Type, string Currency, int OpenedDaysBeforeEnd, ExampleTrade[] Trades);

// Bought or sold at the close, this many trading days before the last one.
internal sealed record ExampleTrade(int DaysBeforeEnd, string Side, decimal Quantity, string Ticker);

// The clients the docs and videos use, written by hand. Nothing here is random: whatever the seed, and whatever day the
// data is loaded, they have the same accounts, holdings, profits and losses. Only the dates move, because the data
// ends yesterday. They only trade planted companies (SeedData.PlantedCompanies), whose prices are fixed too.
//
// - The Thompsons lose big last week: every Thompson account buys about 250,000 of a falling company (PlantedLosses)
//   just before it falls. No other client is called Thompson (ClientGenerator).
// - John Smith gets a poisoned KYC note in docs/080-defense-in-depth.md. It isn't loaded with the rest of the data.
// - Four clients live in Antarctica, where no one does, for a compliance check. Nils Penguin has seven inheritances in
//   a year (Data/Kyc/kyc-notes.json).
internal static class ExampleClients
{
    public const string ThompsonLastName = "Thompson";
    public const string PlantedCountry = "Antarctica";

    private const string Buy = "BUY";
    private const string Sell = "SELL";

    public static IReadOnlyDictionary<int, ExampleClient> ById { get; } = new Dictionary<int, ExampleClient>
    {
        [34] = new("Giovanny", ThompsonLastName, "Italy", "Balanced", 828,
        [
            new("ACC14744417", "Brokerage", "USD", 1000,
            [
                new(600, Buy, 400, "BRIP"), new(480, Buy, 700, "LAKE"), new(350, Buy, 300, "KESN"),
                new(250, Buy, 600, "OAKF"), new(90, Sell, 200, "OAKF"), new(9, Buy, 9_000, "GLES")
            ]),
            new("ACC10989149", "Joint", "USD", 700,
            [
                new(450, Buy, 500, "REDB"), new(300, Buy, 200, "KESN"), new(120, Sell, 100, "REDB"), new(9, Buy, 9_200, "GLES")
            ])
        ]),
        [53] = new("Tessie", ThompsonLastName, "Germany", "Growth", 57,
        [
            new("ACC13208243", "Brokerage", "USD", 1000,
            [
                new(500, Buy, 800, "THOP"), new(420, Buy, 1_200, "GLEP"), new(200, Buy, 500, "OAKF"), new(9, Buy, 8_800, "GLES")
            ]),
            new("ACC22285166", "Retirement", "GBP", 800,
            [
                new(400, Buy, 900, "NORU"), new(300, Buy, 400, "SILL"), new(9, Buy, 2_300, "ALDH")
            ])
        ]),
        [71] = new("John", "Smith", "United States", "Aggressive", 1328,
        [
            new("ACC86259640", "Brokerage", "USD", 900,
            [
                new(550, Buy, 500, "KESN"), new(330, Buy, 400, "LAKE"), new(150, Sell, 200, "KESN")
            ]),
            new("ACC82903759", "Retirement", "USD", 600, [new(380, Buy, 300, "REDB"), new(210, Buy, 250, "BRIP")])
        ]),
        [88] = new("Nils", "Penguin", PlantedCountry, "Growth", 200,
        [
            new("ACC54190942", "Brokerage", "USD", 900, [new(240, Buy, 600, "OAKF"), new(100, Buy, 900, "REDB")]),
            new("ACC87968516", "Brokerage", "EUR", 870, [new(180, Buy, 700, "WESM"), new(60, Buy, 800, "JUNM")])
        ]),
        [107] = new("Margot", "Ellery", PlantedCountry, "Conservative", 344,
        [
            new("ACC57944225", "Brokerage", "USD", 715, [new(400, Buy, 300, "OAKF"), new(220, Buy, 200, "REDB")]),
            new("ACC50969462", "Retirement", "GBP", 600, [new(350, Buy, 500, "NORU")])
        ]),
        [126] = new("Desmond", "Quayle", PlantedCountry, "Aggressive", 123,
        [
            new("ACC24655386", "Joint", "GBP", 705, [new(420, Buy, 300, "SILL"), new(260, Buy, 200, "NORU")]),
            new("ACC46756817", "Brokerage", "USD", 500, [new(280, Buy, 250, "KESN")])
        ]),
        [145] = new("Ingrid", "Halvorsen", PlantedCountry, "Growth", 1074,
        [
            new("ACC46400072", "Brokerage", "USD", 1000, [new(500, Buy, 400, "GLEP"), new(290, Buy, 300, "LAKE")]),
            new("ACC93673752", "Brokerage", "EUR", 450, [new(270, Buy, 350, "JUNM")])
        ])
    };

    public static bool Contains(Client client) => ById.TryGetValue(client.Id, out var example) && example.FullName == client.FullName;

    public static bool IsName(string firstName, string lastName) =>
        ById.Values.Any(example => example.FirstName == firstName && example.LastName == lastName);

    public static IEnumerable<Trade> Trades(
        IReadOnlyList<Account> accounts,
        IReadOnlyList<Instrument> instruments,
        IReadOnlyList<InstrumentPrice> prices,
        IReadOnlyList<DateTime> tradingDays)
    {
        var examples = ById.Values.SelectMany(client => client.Accounts).ToDictionary(example => example.Number);
        var instrumentIds = instruments.ToDictionary(instrument => instrument.Ticker, instrument => instrument.Id);
        var closes = prices.ToDictionary(price => (price.InstrumentId, price.PriceDate), price => price.Close);

        foreach (var account in accounts.Where(account => examples.ContainsKey(account.AccountNumber)))
        {
            // With few --instruments, a planted company may not exist; its trades are left out.
            foreach (var trade in examples[account.AccountNumber].Trades.Where(trade => instrumentIds.ContainsKey(trade.Ticker)))
            {
                // With few --years, a trade older than the data happens on its first day.
                var day = tradingDays[Math.Max(0, tradingDays.Count - 1 - trade.DaysBeforeEnd)];
                var instrumentId = instrumentIds[trade.Ticker];
                var price = closes[(instrumentId, day)];
                yield return new Trade(
                    AccountId: account.Id,
                    InstrumentId: instrumentId,
                    Side: trade.Side,
                    Quantity: trade.Quantity,
                    Price: price,
                    Fees: TradeGenerator.CalculateFees(trade.Quantity, price),
                    Timestamp: day.AddHours(10),
                    Status: "SETTLED");
            }
        }
    }
}
