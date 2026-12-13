using TradingDataGenerator.Models;

namespace TradingDataGenerator.Generation;

// Daily prices follow geometric Brownian motion, the standard textbook model for share prices.
// Each day the price changes by a random percentage: a small steady drift (the instrument's average growth)
// plus a random shock drawn from a normal distribution and scaled by the instrument's volatility.
// Working in percentages means prices can never go negative, and big moves are rare but possible.
internal static class PriceGenerator
{
    private const double OneTradingDayInYears = 1.0 / 252.0;

    public static List<InstrumentPrice> Generate(Random random, IReadOnlyList<Instrument> instruments, IReadOnlyList<DateTime> tradingDays)
    {
        var prices = new List<InstrumentPrice>(instruments.Count * tradingDays.Count);
        var crashing = PlantedLosses.CrashingInstruments(instruments);
        foreach (var instrument in instruments)
        {
            var previousClose = instrument.StartPrice;
            var typicalVolume = 200_000 + random.Next(0, 3_000_000);

            for (var day = 0; day < tradingDays.Count; day++)
            {
                var close = NextClose(random, instrument, previousClose);

                // The planted crash replaces the random move, after drawing it, so every other price stays the same.
                if (crashing.Contains(instrument.Id) && PlantedLosses.DailyFall(day, tradingDays.Count) is { } fall)
                {
                    close = Math.Max(previousClose * fall, 1.0);
                }

                prices.Add(CreateInstrumentPrice(random, instrument.Id, tradingDays[day], previousClose, close, typicalVolume));
                previousClose = close;
            }
        }

        return prices;
    }

    private static double NextClose(Random random, Instrument instrument, double previousClose)
    {
        // The -½σ² term is the standard correction that keeps the average growth equal to the drift.
        var volatility = instrument.AnnualVolatility;
        var drift = (instrument.AnnualDrift - 0.5 * volatility * volatility) * OneTradingDayInYears;
        var shock = volatility * Math.Sqrt(OneTradingDayInYears) * random.NextStandardNormal();

        // Floor at 1.00 so a long losing streak can't leave a share worth fractions of a penny.
        return Math.Max(previousClose * Math.Exp(drift + shock), 1.0);
    }

    private static InstrumentPrice CreateInstrumentPrice(
        Random random, int instrumentId, DateTime tradingDay, double previousClose, double close, int typicalVolume)
    {
        // The open is within ±0.5% of yesterday's close. The high and low reach up to 1% beyond
        // the open and close, so the bar always satisfies Low <= Open, Close <= High.
        var open = previousClose * (1 + (random.NextDouble() - 0.5) * 0.01);
        var high = Math.Max(open, close) * (1 + random.NextDouble() * 0.01);
        var low = Math.Min(open, close) * (1 - random.NextDouble() * 0.01);

        // Volume varies log-normally around the instrument's typical daily volume: usually close to it,
        // occasionally two or three times higher.
        var volume = (long)(typicalVolume * Math.Exp(0.4 * random.NextStandardNormal()));

        return new InstrumentPrice(
            InstrumentId: instrumentId,
            PriceDate: tradingDay,
            Open: RoundMoney(open),
            High: RoundMoney(high),
            Low: RoundMoney(Math.Max(low, 0.5)),
            Close: RoundMoney(close),
            Volume: volume);
    }

    private static decimal RoundMoney(double value) => (decimal)Math.Round(value, 2);
}
