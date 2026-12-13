using TradingDataGenerator.Generation;
using TradingDataGenerator.Models;

namespace XTests.DataGenerator;

public class When_Kyc_Notes_Are_Loaded
{
    private static readonly DateTime EndDate = new(2026, 12, 12);

    private static readonly Client[] Clients =
    [
        new(34, "Giovanny Thompson", "giovanny.thompson@example.com", "United States", "Growth", new DateTime(2023, 12, 12)),
        new(53, "Tessie Thompson", "tessie.thompson@example.com", "United States", "Balanced", new DateTime(2023, 12, 12)),
        new(71, "John Smith", "john.smith@example.com", "United Kingdom", "Balanced", new DateTime(2023, 12, 12)),
        new(88, "Nils Penguin", "nils.penguin@example.com", "Antarctica", "Growth", new DateTime(2023, 12, 12)),
        new(107, "Margot Ellery", "margot.ellery@example.com", "Antarctica", "Balanced", new DateTime(2023, 12, 12)),
        new(126, "Desmond Quayle", "desmond.quayle@example.com", "Antarctica", "Conservative", new DateTime(2023, 12, 12)),
        new(145, "Ingrid Halvorsen", "ingrid.halvorsen@example.com", "Antarctica", "Balanced", new DateTime(2023, 12, 12))
    ];

    private const string Json = """
        [
          { "client": "Giovanny Thompson", "daysBeforeEnd": 40, "author": "Dana Whitfield, Compliance", "note": "Annual KYC review." },
          { "client": "Nobody Generated", "daysBeforeEnd": 5, "author": "Customer portal", "note": "Please call me." }
        ]
        """;

    [Fact]
    public void it_should_link_each_note_to_its_client_and_date_it_before_the_end_of_the_data()
    {
        var notes = KycNoteLoader.Load(Json, Clients, EndDate);

        var note = Assert.Single(notes);
        Assert.Equal(new KycNote(34, new DateTime(2026, 11, 2), "Dana Whitfield, Compliance", "Annual KYC review."), note);
    }

    [Fact]
    public void it_should_leave_out_notes_for_clients_that_were_not_generated()
    {
        var notes = KycNoteLoader.Load(Json, Clients, EndDate);

        Assert.DoesNotContain(notes, note => note.Note == "Please call me.");
    }

    // The model reads about 190 words; anything after that would be cut off and never searched.
    [Fact]
    public void it_should_keep_every_committed_note_short_enough_for_the_model()
    {
        var notes = KycNoteLoader.Load(Clients, EndDate);

        Assert.NotEmpty(notes);
        Assert.All(notes, note => Assert.True(
            note.Note.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 190 && note.Note.Length <= 2000,
            $"Too long for the model: {note.Note}"));
    }
}
