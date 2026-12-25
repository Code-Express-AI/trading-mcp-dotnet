namespace TradingMcp.Model;

public sealed record AnalystReportChunk(
    string Title,
    string Author,
    DateTime ReportDate,
    string Status,
    string Sector,
    string Text,
    decimal Similarity);
