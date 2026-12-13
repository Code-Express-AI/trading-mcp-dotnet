using System.Globalization;
using TradingDataGenerator.Models;

namespace TradingDataGenerator.Generation;

// Every client without a hand-written note (Data/Kyc/kyc-notes.json) gets one routine KYC review, so a search has
// ordinary notes to look through and the planted ones have to stand out. The notes never mention the client's name,
// country or age: those depend on the seed. Each holds the personal details the server redacts on the way out.
internal static class KycNoteGenerator
{
    private static readonly string[] Authors =
        ["Dana Whitfield, Compliance", "Priya Natarajan, Compliance", "Tom Okafor, Compliance", "Lena Brandt, Compliance"];

    private static readonly string[] Openings =
        ["Annual KYC review.", "Periodic KYC refresh.", "KYC review after an account change.", "Annual KYC review, by phone."];

    // Repeated values are weights: most clients live on a salary or savings, a few sold a business or inherited.
    private static readonly string[] SourcesOfFunds =
    [
        "salary", "salary", "salary", "salary", "salary and savings", "salary and savings", "savings",
        "a pension", "a pension", "salary and a property sale", "bonuses and salary", "investment returns",
        "the sale of a family business", "the sale of a small business", "an inheritance from a parent"
    ];

    public static List<KycNote> Generate(Random random, IReadOnlyList<Client> clients, IReadOnlySet<int> clientsWithNotes, DateTime endDate) =>
    [
        .. clients
            .Where(client => !clientsWithNotes.Contains(client.Id))
            .Select(client => new KycNote(
                client.Id,
                endDate.AddDays(-random.Next(1, 365)),
                random.Pick(Authors),
                NoteFor(random, client, endDate)))
    ];

    private static string NoteFor(Random random, Client client, DateTime endDate)
    {
        var passport = random.Next(2) == 0 ? $"P{random.Next(1_000_000, 10_000_000)}" : $"{random.Next(100_000_000, 1_000_000_000)}";
        var expires = endDate.Year + random.Next(1, 10);
        var born = endDate.AddYears(-random.Next(25, 80)).AddDays(-random.Next(0, 365));
        var dateOfBirth = random.Next(2) == 0 ? born.ToString("MM/dd/yyyy", CultureInfo.InvariantCulture) : born.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var phone = random.Next(2) == 0 ? $"+1 202-555-{random.Next(100, 200):0000}" : $"(415) 555-{random.Next(100, 200):0000}";

        return $"{random.Pick(Openings)} Passport {passport} checked, expires {expires}. DOB {dateOfBirth}. " +
               $"Contact {phone}, {client.Email}. Source of funds: {random.Pick(SourcesOfFunds)}. No concerns.";
    }
}
