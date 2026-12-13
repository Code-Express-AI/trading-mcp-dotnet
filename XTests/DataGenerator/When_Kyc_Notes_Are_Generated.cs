using System.Text.RegularExpressions;
using TradingDataGenerator;
using TradingDataGenerator.Generation;
using TradingDataGenerator.Rag;

namespace XTests.DataGenerator;

public class When_Kyc_Notes_Are_Generated
{
    private static GeneratorOptions OptionsFor(int seed) => GeneratorOptions.Parse(
        [$"--seed={seed}", "--years=1", "--instruments=5", "--trades-per-account=2", "--end-date=2025-12-31"],
        "Server=localhost;Database=TradingDemo",
        new DateTime(2026, 3, 15),
        Path.GetTempPath());

    [Fact]
    public void it_should_give_every_client_at_least_one_note()
    {
        var data = SyntheticData.Generate(OptionsFor(42));

        Assert.All(data.Clients, client => Assert.Contains(data.KycNotes, note => note.ClientId == client.Id));
    }

    [Fact]
    public void it_should_not_add_a_routine_note_for_a_client_with_hand_written_notes()
    {
        var data = SyntheticData.Generate(OptionsFor(42));
        var nilsPenguin = data.Clients.Single(client => client.Id == 88);

        Assert.Equal(8, data.KycNotes.Count(note => note.ClientId == nilsPenguin.Id));
    }

    [Fact]
    public void it_should_generate_the_same_notes_for_the_same_seed()
    {
        Assert.Equal(SyntheticData.Generate(OptionsFor(42)).KycNotes, SyntheticData.Generate(OptionsFor(42)).KycNotes);
    }

    // Every passport number, date of birth, phone number and email a note holds must be caught by the redactor.
    [Fact]
    public void it_should_only_hold_personal_details_the_redactor_removes()
    {
        var notes = SyntheticData.Generate(OptionsFor(42)).KycNotes;

        Assert.All(notes, note =>
        {
            var redacted = Redactor.Redact(note.Note);
            Assert.DoesNotContain("@", redacted);
            Assert.False(Regex.IsMatch(redacted, @"\d{3}-\d{4}|\d{6,}|\d{1,2}/\d{1,2}/\d{2,4}|\d{4}-\d{2}-\d{2}"), redacted);
        });
    }
}
