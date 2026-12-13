namespace TradingMcp.Model;

public sealed record KycNote(
    string ClientName,
    DateTime NoteDate,
    string Author,
    string Note,
    decimal Similarity);
