using TradingMcp.Model;

namespace TradingMcp.Repository;

public interface ITradingRepository
{
    Task<IReadOnlyList<DatasetInfo>> GetDatasetInfo(CancellationToken ct);
    Task<IReadOnlyList<Instrument>> SearchInstruments(string text, CancellationToken ct);
    Task<IReadOnlyList<Price>> GetPriceHistory(string ticker, DateOnly? from, DateOnly? to, CancellationToken ct);
    Task<IReadOnlyList<Mover>> GetTopMovers(DateOnly? date, int count, CancellationToken ct);
    Task<IReadOnlyList<Client>> FindClients(string? name, string? country, CancellationToken ct);
    Task<IReadOnlyList<Account>> GetAccounts(Guid clientKey, CancellationToken ct);
    Task<IReadOnlyList<Trade>> ListTrades(
        Guid accountKey, DateOnly? from, DateOnly? to, string? ticker, int page, CancellationToken ct);
    Task<IReadOnlyList<Position>> GetPositions(Guid accountKey, CancellationToken ct);
    Task<IReadOnlyList<ClientPosition>> GetClientPositions(Guid clientKey, CancellationToken ct);
    Task<IReadOnlyList<SectorSummary>> GetPortfolioSummary(Guid accountKey, CancellationToken ct);
    Task<IReadOnlyList<KycNote>> SearchKycNotes(float[] embedding, string? clientName, CancellationToken ct);
    Task<IReadOnlyList<AnalystReportChunk>> SearchAnalystReports(float[] embedding, CancellationToken ct);
    Task WriteAuditAsync(
        string caller, string tool, string parameters, int? rows, int durationMs, bool success, string? error,
        string? host, string? toolCallId);
}
