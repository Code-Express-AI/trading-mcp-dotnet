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

    // The analyst reports about the Medicine Access Bill name these companies (Data/AnalystReports), so they exist
    // for any seed, as instruments 1 to 3, with the tickers BRIP, GLEP and THOP.
    public static IReadOnlyList<(string Prefix, string Suffix)> PlantedCompanies { get; } =
        [("Brightwater", "Pharma"), ("Glenhaven", "Pharma"), ("Thornbury", "Pharma")];

    public static bool IsPlantedCompany(Instrument instrument) =>
        PlantedCompanies.Any(company => instrument.Name == $"{company.Prefix} {company.Suffix}");

    // These clients always exist, whatever the seed or Bogus version. The docs and videos search for "Thompson",
    // John Smith holds a planted KYC note for the prompt-injection tests, and the four clients in Antarctica (where
    // no one lives) are for a compliance check: Nils Penguin has seven inheritances in a year (Data/Kyc/kyc-notes.json).
    // A null country is picked at random, as for any other client. Each gets at least two
    // accounts (AccountGenerator) and is visible to every token (CallerClientGenerator), as is every other Thompson,
    // so a search for "Thompson" always finds at least four accounts. With seed 42, Bogus picks the Thompsons anyway.
    public const string ExampleLastName = "Thompson";
    public const int ExampleClientMinimumAccounts = 2;

    public const string PlantedCountry = "Antarctica";

    public static IReadOnlyDictionary<int, (string FirstName, string LastName, string? Country)> ExampleClients { get; } =
        new Dictionary<int, (string, string, string?)>
        {
            [34] = ("Giovanny", ExampleLastName, null),
            [53] = ("Tessie", ExampleLastName, null),
            [71] = ("John", "Smith", null),
            [88] = ("Nils", "Penguin", PlantedCountry),
            [107] = ("Margot", "Ellery", PlantedCountry),
            [126] = ("Desmond", "Quayle", PlantedCountry),
            [145] = ("Ingrid", "Halvorsen", PlantedCountry)
        };

    public static bool IsExampleClient(Client client) =>
        client.FullName.EndsWith($" {ExampleLastName}", StringComparison.Ordinal)
        || ExampleClients.Values.Any(example => client.FullName == $"{example.FirstName} {example.LastName}");

    public static bool IsExampleClientName(string firstName, string lastName) =>
        ExampleClients.Values.Any(example => example.FirstName == firstName && example.LastName == lastName);
}
