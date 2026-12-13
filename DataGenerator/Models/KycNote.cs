namespace TradingDataGenerator.Models;

internal sealed record KycNote(int ClientId, DateTime NoteDate, string Author, string Note);
