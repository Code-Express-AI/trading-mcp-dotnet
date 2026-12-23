namespace TradingMcp.Model;

public sealed record Account(
    Guid AccountKey,
    string AccountNumber,
    string ClientName,
    string AccountType,
    string BaseCurrency,
    DateTime OpenedOn);
