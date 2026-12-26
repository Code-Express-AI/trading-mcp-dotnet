using System.Text.Json;
using TradingDataGenerator.Models;

namespace TradingDataGenerator.Generation;

// The KYC notes are written by hand, not generated: random text would give meaningless embeddings. They live in
// Data/Kyc/kyc-notes.json, so they're the same for every seed. Each names its client, one ExampleClients guarantees (such as
// Giovanny Thompson or John Smith), and is dated a number of days before the end of the data. With fewer clients than the
// default, a named client may not exist; its notes are left out.
internal static class KycNoteLoader
{
    private static readonly string NotesFile = Path.Combine(AppContext.BaseDirectory, "Data", "Kyc", "kyc-notes.json");

    public static List<KycNote> Load(IReadOnlyList<Client> clients, DateTime endDate) =>
        Load(File.ReadAllText(NotesFile), clients, endDate);

    internal static List<KycNote> Load(string json, IReadOnlyList<Client> clients, DateTime endDate)
    {
        var notes = JsonSerializer.Deserialize<List<NoteFile>>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? [];
        // Random clients can share a name, but no one else gets a planted client's name (ClientGenerator).
        var clientIds = clients.GroupBy(client => client.FullName).ToDictionary(group => group.Key, group => group.First().Id);
        return
        [
            .. notes
                .Where(note => clientIds.ContainsKey(note.Client))
                .Select(note => new KycNote(clientIds[note.Client], endDate.AddDays(-note.DaysBeforeEnd), note.Author, note.Note))
        ];
    }

    private sealed record NoteFile(string Client, int DaysBeforeEnd, string Author, string Note);
}
