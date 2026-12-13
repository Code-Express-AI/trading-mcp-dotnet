namespace TradingDataGenerator;

internal static class ExitCodes
{
    public const int Success = 0;
    public const int InvalidOptions = 1;
    public const int DatabaseAlreadyContainsData = 2;
    public const int DatabaseError = 3;
    public const int NoDataToEmbed = 4;
    public const int ModelDownloadFailed = 5;
}
