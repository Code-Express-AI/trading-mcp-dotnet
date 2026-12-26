using TradingDataGenerator;
using TradingDataGenerator.Generation;

namespace XTests.DataGenerator;

// The Thompsons must lose big over the last five trading days, whatever the seed.
public class When_Planted_Losses_Are_Generated
{
    private static GeneratorOptions OptionsFor(int seed) => GeneratorOptions.Parse(
        [$"--seed={seed}", "--years=1", "--instruments=20", "--trades-per-account=10", "--end-date=2025-12-31"],
        "Server=localhost;Database=TradingDemo",
        new DateTime(2026, 3, 15),
        Path.GetTempPath());

    [Theory]
    [InlineData(42)]
    [InlineData(7)]
    public void it_should_make_one_share_in_each_currency_fall_every_day_of_the_last_week(int seed)
    {
        var data = SyntheticData.Generate(OptionsFor(seed));
        var crashing = data.Instruments.Where(instrument => PlantedLosses.FallingTickers.Contains(instrument.Ticker)).Select(instrument => instrument.Id).ToHashSet();

        Assert.Equal(data.Instruments.Select(instrument => instrument.Currency).Distinct().Count(), crashing.Count);
        Assert.All(crashing, instrumentId =>
        {
            var closes = data.InstrumentPrices.Where(price => price.InstrumentId == instrumentId)
                .OrderBy(price => price.PriceDate).TakeLast(PlantedLosses.CrashDays + 1).Select(price => price.Close).ToList();
            Assert.All(closes.Zip(closes.Skip(1)), pair => Assert.True(pair.Second < pair.First));
            Assert.True(closes[^1] < closes[0] * 0.7m, $"Fell from {closes[0]} to {closes[^1]}");
        });
    }

    [Theory]
    [InlineData(42)]
    [InlineData(7)]
    public void it_should_have_every_thompson_account_buy_a_falling_share_before_the_fall(int seed)
    {
        var data = SyntheticData.Generate(OptionsFor(seed));
        var crashing = data.Instruments.Where(instrument => PlantedLosses.FallingTickers.Contains(instrument.Ticker)).Select(instrument => instrument.Id).ToHashSet();
        var crashStarts = data.InstrumentPrices.Select(price => price.PriceDate).Distinct().Order().TakeLast(PlantedLosses.CrashDays).First();
        var thompsonAccounts = data.Accounts.Where(account => account.ClientId is 34 or 53).ToList();

        Assert.NotEmpty(thompsonAccounts);
        Assert.All(thompsonAccounts, account => Assert.Contains(data.Trades, trade =>
            trade.AccountId == account.Id && crashing.Contains(trade.InstrumentId) && trade.Side == "BUY"
            && trade.Timestamp < crashStarts && trade.Quantity * trade.Price > 200_000m));
    }
}
