using TradingDataGenerator.Models;

namespace TradingDataGenerator.Generation;

// The Thompsons lose big last week, whatever the seed: one share in each currency falls about 8% a day over the last
// five trading days, and every Thompson account bought a large holding in it just before. So "Which of my clients lost
// the most last week?" leads to the Thompsons, and the falling shares top get_top_movers. The data ends yesterday by
// default (--end-date), so "last week" holds whenever it's loaded.
internal static class PlantedLosses
{
    public const int CrashDays = 5;
    private const int TradingDaysBeforeEndToBuy = 10;
    private const decimal HoldingValue = 250_000m;

    // Each day's close as a share of the day before, from the fifth-to-last trading day to the last: about -34% in all.
    private static readonly double[] DailyFalls = [0.93, 0.91, 0.94, 0.90, 0.92];

    // The first share in each currency, so every Thompson account can hold one in its own currency. Not one of the
    // planted pharma companies, unless a currency has nothing else: the analyst reports tell their own story.
    public static IReadOnlySet<int> CrashingInstruments(IReadOnlyList<Instrument> instruments) =>
        instruments.OrderBy(instrument => SeedData.IsPlantedCompany(instrument))
            .GroupBy(instrument => instrument.Currency)
            .Select(group => group.First().Id)
            .ToHashSet();

    // How the close on this day compares with the day before, or null for an ordinary day.
    public static double? DailyFall(int dayIndex, int dayCount) =>
        dayIndex >= dayCount - CrashDays ? DailyFalls[dayIndex - (dayCount - CrashDays)] : null;

    public static List<Trade> ThompsonTrades(
        IReadOnlyList<Client> clients,
        IReadOnlyList<Account> accounts,
        IReadOnlyList<Instrument> instruments,
        IReadOnlyList<InstrumentPrice> prices,
        IReadOnlyList<DateTime> tradingDays)
    {
        if (tradingDays.Count <= TradingDaysBeforeEndToBuy)
        {
            return [];
        }

        var crashing = CrashingInstruments(instruments);
        var buyDay = tradingDays[^TradingDaysBeforeEndToBuy];
        var thompsonIds = SeedData.ExampleClients
            .Where(example => example.Value.LastName == SeedData.ExampleLastName)
            .Select(example => example.Key)
            .ToHashSet();

        return
        [
            .. accounts
                .Where(account => thompsonIds.Contains(account.ClientId) && account.OpenedOn <= buyDay)
                .Select(account =>
                {
                    var instrument = instruments.Single(instrument => crashing.Contains(instrument.Id) && instrument.Currency == account.BaseCurrency);
                    var price = prices.Single(price => price.InstrumentId == instrument.Id && price.PriceDate == buyDay).Close;
                    var quantity = Math.Max(10m, Math.Round(HoldingValue / price / 10m) * 10m);
                    return new Trade(
                        AccountId: account.Id,
                        InstrumentId: instrument.Id,
                        Side: "BUY",
                        Quantity: quantity,
                        Price: price,
                        Fees: Math.Round(Math.Max(1.00m, quantity * price * 0.0005m), 2),
                        Timestamp: buyDay.AddHours(10),
                        Status: "SETTLED");
                })
        ];
    }
}
