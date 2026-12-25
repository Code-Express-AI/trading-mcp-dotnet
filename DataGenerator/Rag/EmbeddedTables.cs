using Microsoft.Data.SqlClient;

namespace TradingDataGenerator.Rag;

// Every table with an Embedding column. --embeddings-only and --all fill the empty ones, table by table.
// To add a table that's searched by meaning, add one line.
// - Redact is true for text that holds personal details: the vector is then made from the redacted text, so it can't
//   reveal a passport number either.
// - LoadMissingText is for text that comes from files rather than the data generator, such as markdown documents.
//   It runs first, and inserts only what isn't in the table yet, so it needs no --reset. It gets an open connection
//   and the model's token counter, for MarkdownChunker. Leave it out when the data generator loads the text.
internal sealed record EmbeddedTable(
    string Description,
    string Table,
    string IdColumn,
    string TextColumn,
    bool Redact,
    Func<SqlConnection, Func<string, int>, Task>? LoadMissingText = null);

internal static class EmbeddedTables
{
    public static IReadOnlyList<EmbeddedTable> All { get; } =
    [
        new("KYC notes", "trading.KycNote", "KycNoteId", "Note", Redact: true),
        new("analyst report chunks", "trading.AnalystReportChunk", "AnalystReportChunkId", "ChunkText", Redact: false,
            LoadMissingText: (connection, countTokens) => AnalystReportLoader.LoadMissingAsync(connection, countTokens))
    ];
}
