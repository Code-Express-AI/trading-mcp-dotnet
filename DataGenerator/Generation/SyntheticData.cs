using TradingDataGenerator.Models;

namespace TradingDataGenerator.Generation;

internal static class SyntheticData
{
    // The same seed and end date always produce the same data. Each step has its own Random: the number of trading days
    // changes with the end date, and sharing one would let that change every step after the prices.
    // The example clients and planted companies aren't random at all (ExampleClients, SeedData.PlantedCompanies).
    public static GeneratedData Generate(GeneratorOptions options)
    {
        var endDate = options.EndDate;
        var startDate = endDate.AddYears(-options.Years);
        Console.WriteLine($"Generating synthetic data (seed {options.Seed}, {startDate:yyyy-MM-dd} to {endDate:yyyy-MM-dd})...");

        var tradingDays = TradingCalendar.GetTradingDays(startDate, endDate);
        var instruments = InstrumentGenerator.Generate(new Random(options.Seed), options.InstrumentCount);
        var prices = PriceGenerator.Generate(new Random(options.Seed), instruments, tradingDays);
        var clients = ClientGenerator.Generate(options.Seed, options.ClientCount, tradingDays[0]);
        var accounts = AccountGenerator.Generate(new Random(options.Seed), clients, instruments, tradingDays[0], tradingDays[^1]);
        var exampleClientIds = clients.Where(ExampleClients.Contains).Select(client => client.Id).ToHashSet();
        var randomAccounts = accounts.Where(account => !exampleClientIds.Contains(account.ClientId)).ToList();
        var trades = TradeGenerator.Generate(new Random(options.Seed), randomAccounts, instruments, prices, tradingDays, options.TradesPerAccount)
            .Concat(ExampleClients.Trades(accounts, instruments, prices, tradingDays))
            .OrderBy(trade => trade.Timestamp)
            .ToList();

        var callerClients = CallerClientGenerator.Generate(clients);
        var handWrittenNotes = KycNoteLoader.Load(clients, endDate);
        var kycNotes = handWrittenNotes
            .Concat(KycNoteGenerator.Generate(new Random(options.Seed), clients, handWrittenNotes.Select(note => note.ClientId).ToHashSet(), endDate))
            .ToList();

        return new GeneratedData(instruments, prices, clients, accounts, trades, callerClients, kycNotes);
    }
}
