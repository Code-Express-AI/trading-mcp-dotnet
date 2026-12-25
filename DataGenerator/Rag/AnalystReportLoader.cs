using Microsoft.Data.SqlClient;

namespace TradingDataGenerator.Rag;

// The analyst reports are markdown files in Data/AnalystReports, one report per file, written by hand so the same
// reports exist for every seed. Each starts with front matter (key: value lines between two --- lines): title, author,
// daysBeforeEnd, status and sector. A report is dated a number of days before the last day of prices in the database,
// as the KYC notes are, so it follows the data whatever its end date.
// --embeddings-only and --all load the files not in the database yet, split into chunks by MarkdownChunker; --reset
// deletes them, so they reload with dates that match the new data.
internal static class AnalystReportLoader
{
    private static readonly string ReportsDirectory = Path.Combine(AppContext.BaseDirectory, "Data", "AnalystReports");

    private static readonly string[] Statuses = ["Draft", "Published"];

    public static async Task LoadMissingAsync(SqlConnection connection, Func<string, int> countTokens)
    {
        var loaded = await LoadedFileNamesAsync(connection);
        var files = Directory.GetFiles(ReportsDirectory, "*.md").Order().Where(file => !loaded.Contains(Path.GetFileName(file))).ToList();
        if (files.Count == 0)
        {
            return;
        }

        var endDate = await LastPriceDateAsync(connection);
        foreach (var file in files)
        {
            var report = Parse(Path.GetFileName(file), await File.ReadAllTextAsync(file), endDate, countTokens);
            await InsertAsync(connection, report);
        }

        Console.WriteLine($"Loaded {files.Count} analyst reports.");
    }

    internal static AnalystReport Parse(string fileName, string text, DateTime endDate, Func<string, int> countTokens)
    {
        var (frontMatter, markdown) = SplitFrontMatter(fileName, text);

        string Field(string key) =>
            frontMatter.TryGetValue(key, out var value) && value.Length > 0
                ? value
                : throw new InvalidDataException($"{fileName}: the front matter has no '{key}'.");

        var status = Field("status");
        if (!Statuses.Contains(status))
        {
            throw new InvalidDataException($"{fileName}: status must be Draft or Published, not '{status}'.");
        }

        if (!int.TryParse(Field("daysBeforeEnd"), out var daysBeforeEnd) || daysBeforeEnd < 0)
        {
            throw new InvalidDataException($"{fileName}: daysBeforeEnd must be a whole number of days, 0 or more.");
        }

        var title = Field("title");
        return new AnalystReport(fileName, title, Field("author"), endDate.AddDays(-daysBeforeEnd), status, Field("sector"),
            MarkdownChunker.Split(markdown, title, countTokens));
    }

    private static (Dictionary<string, string> FrontMatter, string Markdown) SplitFrontMatter(string fileName, string text)
    {
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        var end = Array.IndexOf(lines, "---", 1);
        if (lines[0] != "---" || end < 0)
        {
            throw new InvalidDataException($"{fileName}: the file must start with front matter between two '---' lines.");
        }

        var frontMatter = lines[1..end]
            .Where(line => line.Contains(':'))
            .Select(line => line.Split(':', 2))
            .ToDictionary(parts => parts[0].Trim(), parts => parts[1].Trim());
        return (frontMatter, string.Join('\n', lines[(end + 1)..]));
    }

    private static async Task<HashSet<string>> LoadedFileNamesAsync(SqlConnection connection)
    {
        await using var command = new SqlCommand("SELECT FileName FROM trading.AnalystReport", connection);
        await using var reader = await command.ExecuteReaderAsync();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (await reader.ReadAsync())
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }

    private static async Task<DateTime> LastPriceDateAsync(SqlConnection connection)
    {
        await using var command = new SqlCommand("SELECT MAX(PriceDate) FROM trading.InstrumentPrice", connection);
        return await command.ExecuteScalarAsync() is DateTime date
            ? date
            : throw new InvalidOperationException("There are no prices to date the analyst reports by. Load the data first: dotnet run --project DataGenerator");
    }

    // A report and its chunks go in together, or not at all.
    private static async Task InsertAsync(SqlConnection connection, AnalystReport report)
    {
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
        await using var insertReport = new SqlCommand("""
            INSERT trading.AnalystReport (FileName, Title, Author, ReportDate, Status, Sector)
            OUTPUT inserted.AnalystReportId
            VALUES (@FileName, @Title, @Author, @ReportDate, @Status, @Sector)
            """, connection, transaction);
        insertReport.Parameters.AddWithValue("@FileName", report.FileName);
        insertReport.Parameters.AddWithValue("@Title", report.Title);
        insertReport.Parameters.AddWithValue("@Author", report.Author);
        insertReport.Parameters.Add("@ReportDate", System.Data.SqlDbType.Date).Value = report.ReportDate;
        insertReport.Parameters.AddWithValue("@Status", report.Status);
        insertReport.Parameters.AddWithValue("@Sector", report.Sector);
        var reportId = (int)(await insertReport.ExecuteScalarAsync())!;

        foreach (var chunk in report.Chunks)
        {
            await using var insertChunk = new SqlCommand("""
                INSERT trading.AnalystReportChunk (AnalystReportId, ChunkNumber, Heading, ChunkText)
                VALUES (@AnalystReportId, @ChunkNumber, @Heading, @ChunkText)
                """, connection, transaction);
            insertChunk.Parameters.AddWithValue("@AnalystReportId", reportId);
            insertChunk.Parameters.AddWithValue("@ChunkNumber", chunk.Number);
            insertChunk.Parameters.AddWithValue("@Heading", chunk.Heading);
            insertChunk.Parameters.AddWithValue("@ChunkText", chunk.Text);
            await insertChunk.ExecuteNonQueryAsync();
        }

        await transaction.CommitAsync();
    }
}

internal sealed record AnalystReport(
    string FileName, string Title, string Author, DateTime ReportDate, string Status, string Sector, List<MarkdownChunk> Chunks);
