using TradingDataGenerator.Models;

namespace TradingDataGenerator.Generation;

internal static class SeedData
{
    public static IReadOnlyList<string> Countries { get; } =
        ["United Kingdom", "United States", "Germany", "France", "Ireland", "Netherlands", "Spain", "Italy"];

    public static IReadOnlyList<string> RiskProfiles { get; } = ["Conservative", "Balanced", "Growth", "Aggressive"];

    // Repeated values are weights: half of all accounts are brokerage accounts.
    public static IReadOnlyList<string> AccountTypes { get; } = ["Brokerage", "Brokerage", "Retirement", "Joint"];

    // Weighted 60% USD, 20% GBP, 20% EUR.
    public static IReadOnlyList<string> Currencies { get; } =
        ["USD", "USD", "USD", "USD", "USD", "USD", "GBP", "GBP", "EUR", "EUR"];

    public static IReadOnlyList<string> CompanyNamePrefixes { get; } =
    [
        "Aldergate", "Brightwater", "Cinderfall", "Dunmore", "Eastvale", "Falconer", "Glenhaven",
        "Harrowgate", "Ironbridge", "Juniper", "Kestrel", "Lakemont", "Marlowe", "Northgate",
        "Oakhurst", "Pinecrest", "Quillfield", "Redstone", "Silverpine", "Thornbury", "Umberfield",
        "Valewood", "Westmere", "Yarrow", "Zephyrine"
    ];

    // The suffix sets the sector and its typical behaviour: annual drift (average growth)
    // and annual volatility (how much the price swings). Technology grows fastest and swings most;
    // utilities are slow and steady.
    public static IReadOnlyDictionary<string, (string Sector, double AnnualDrift, double AnnualVolatility)> CompanyNameSuffixes { get; } =
        new Dictionary<string, (string, double, double)>
        {
            ["Holdings"] = ("Financials", 0.07, 0.22),
            ["Bank"] = ("Financials", 0.06, 0.20),
            ["Capital"] = ("Financials", 0.08, 0.25),
            ["Insurance"] = ("Financials", 0.05, 0.16),
            ["Energy"] = ("Energy", 0.05, 0.32),
            ["Utilities"] = ("Utilities", 0.04, 0.14),
            ["Pharma"] = ("Healthcare", 0.09, 0.28),
            ["Systems"] = ("Technology", 0.12, 0.35),
            ["Networks"] = ("Technology", 0.11, 0.33),
            ["Foods"] = ("Consumer Staples", 0.05, 0.15),
            ["Retail"] = ("Consumer Discretionary", 0.06, 0.24),
            ["Motors"] = ("Consumer Discretionary", 0.06, 0.30),
            ["Logistics"] = ("Industrials", 0.07, 0.21),
            ["Materials"] = ("Materials", 0.06, 0.26),
            ["Media"] = ("Communication", 0.07, 0.27)
        };

    public static int MaxInstruments => CompanyNamePrefixes.Count * CompanyNameSuffixes.Count;

    // These companies exist for any seed, as the first instruments, with a fixed ticker, currency and price history
    // (PriceGenerator), ending at LastClose. The analyst reports about the Medicine Access Bill name the first three
    // (Data/AnalystReports), and the example clients trade only these (ExampleClients).
    public static IReadOnlyList<PlantedCompany> PlantedCompanies { get; } =
    [
        new("Brightwater", "Pharma", "BRIP", "USD", 59.29),
        new("Glenhaven", "Pharma", "GLEP", "USD", 10.15),
        new("Thornbury", "Pharma", "THOP", "USD", 27.77),
        new("Glenhaven", "Systems", "GLES", "USD", 18.16),
        new("Aldergate", "Holdings", "ALDH", "GBP", 70.67),
        new("Cinderfall", "Retail", "CINR", "EUR", 94.69),
        new("Kestrel", "Networks", "KESN", "USD", 84.50),
        new("Lakemont", "Energy", "LAKE", "USD", 34.20),
        new("Oakhurst", "Foods", "OAKF", "USD", 52.60),
        new("Redstone", "Bank", "REDB", "USD", 60.67),
        new("Northgate", "Utilities", "NORU", "GBP", 32.30),
        new("Silverpine", "Logistics", "SILL", "GBP", 45.80),
        new("Westmere", "Motors", "WESM", "EUR", 33.10),
        new("Juniper", "Media", "JUNM", "EUR", 29.75)
    ];

    public static PlantedCompany? FindPlantedCompany(Instrument instrument) =>
        PlantedCompanies.FirstOrDefault(company => company.Ticker == instrument.Ticker);
}

internal sealed record PlantedCompany(string Prefix, string Suffix, string Ticker, string Currency, double LastClose);
