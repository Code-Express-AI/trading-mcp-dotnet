namespace TradingMcp.Model;

public sealed record Client(
    Guid ClientKey,
    string ClientName,
    string Country,
    string RiskProfile,
    int Accounts);
