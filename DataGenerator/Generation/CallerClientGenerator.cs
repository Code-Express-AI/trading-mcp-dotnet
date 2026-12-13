using TradingDataGenerator.Models;

namespace TradingDataGenerator.Generation;

// Which clients each trader sees (row-level security, sql/02_security.sql). Compliance sees every client through its
// role, so it needs no rows here. The clients are split into quarters: one each for the copilot, claude and inspector
// tokens, and one that all three share. Every example client (SeedData) is in the shared quarter, so the docs' example
// names work with any token, except the clients in Antarctica: they're behind the information barrier, and no trader
// sees them. An Entra user or app is added by its object ID; see docs/04-azure-deployment.md.
internal static class CallerClientGenerator
{
    private static readonly string[] TraderTokens = ["copilot", "claude", "inspector"];

    public static List<CallerClient> Generate(IReadOnlyList<Client> clients) =>
        clients.SelectMany(client => TradersOf(client).Select(caller => new CallerClient(caller, client.Id))).ToList();

    private static IEnumerable<string> TradersOf(Client client)
    {
        if (client.Country == SeedData.PlantedCountry)
        {
            return [];
        }

        var quarter = client.Id % 4;
        return quarter == 0 || SeedData.IsExampleClient(client) ? TraderTokens : [TraderTokens[quarter - 1]];
    }
}
