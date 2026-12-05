using ModelContextProtocol;

namespace TradingMcp.Repository;

// The database is resuming or briefly unavailable (Azure SQL error 40613, for example a serverless
// database waking after being idle). The message goes to the model, so it knows to wait and ask again.
public sealed class DatabaseUnavailableException() : McpException(
    "The database is starting up or briefly unavailable. Wait about a minute, then call this tool again with the same arguments.");
