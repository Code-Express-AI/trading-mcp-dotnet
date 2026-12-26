namespace TradingDataGenerator.Generation;

// One planted company in each currency falls about 8% a day over the last five trading days. The Thompsons bought them
// just before (ExampleClients), so "Which of my clients lost the most last week?" leads to the Thompsons, and the
// falling shares top get_top_movers. The data ends yesterday by default (--end-date).
internal static class PlantedLosses
{
    public const int CrashDays = 5;

    public static IReadOnlySet<string> FallingTickers { get; } = new HashSet<string> { "GLES", "ALDH", "CINR" };

    // Each day's close as a share of the day before, from the fifth-to-last trading day to the last: about -34% in all.
    private static readonly double[] DailyFalls = [0.93, 0.91, 0.94, 0.90, 0.92];

    // How the close on this day compares with the day before, or null for an ordinary day.
    public static double? DailyFall(string ticker, int dayIndex, int dayCount) =>
        FallingTickers.Contains(ticker) && dayIndex >= dayCount - CrashDays ? DailyFalls[dayIndex - (dayCount - CrashDays)] : null;
}
