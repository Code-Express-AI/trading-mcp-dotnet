using Microsoft.Data.SqlClient;

namespace TradingDataGenerator;

// The Docker setup keeps its passwords in the .env file that docker compose reads. Using the same file here
// means the Docker walkthrough needs no connection string, and the password never appears on the command line.
internal static class EnvFile
{
    private const string FileName = ".env";

    public static string BuildDockerConnectionString(string startDirectory) => ReadDockerSetup(startDirectory).ConnectionString;

    // The connection string, plus what the data generator needs to create the database if it's missing: the sql
    // folder next to the .env file, and the mcp_reader password (null if .env doesn't set it).
    public static (string ConnectionString, LocalDatabase Local) ReadDockerSetup(string startDirectory)
    {
        var path = Find(startDirectory) ?? throw new EnvFileNotFoundException(startDirectory);
        var values = Read(path);

        if (!values.TryGetValue("SA_PASSWORD", out var password) || string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOptionsException($"{path} doesn't set SA_PASSWORD. Copy the line from .env.example and set a password.");
        }

        Console.WriteLine($"Using SA_PASSWORD from {path}");
        var connectionString = new SqlConnectionStringBuilder
        {
            DataSource = "localhost,1433",
            InitialCatalog = "TradingDemo",
            UserID = "sa",
            Password = password,
            Encrypt = true,
            TrustServerCertificate = true,
            ConnectTimeout = 5
        }.ConnectionString;

        var readerPassword = values.GetValueOrDefault("MCP_READER_PASSWORD");
        var socReaderPassword = values.GetValueOrDefault("SOC_READER_PASSWORD");
        return (connectionString, new LocalDatabase(
            Path.Combine(Path.GetDirectoryName(path)!, "sql"),
            string.IsNullOrWhiteSpace(readerPassword) ? null : readerPassword,
            string.IsNullOrWhiteSpace(socReaderPassword) ? null : socReaderPassword));
    }

    // Searches upwards, so it works from the repository root or from the DataGenerator folder.
    private static string? Find(string startDirectory)
    {
        for (var directory = new DirectoryInfo(startDirectory); directory is not null; directory = directory.Parent)
        {
            var path = Path.Combine(directory.FullName, FileName);
            if (File.Exists(path))
            {
                return path;
            }
        }

        return null;
    }

    // KEY=VALUE lines. Blank lines and # comments are skipped, and surrounding quotes are removed.
    private static Dictionary<string, string> Read(string path)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var rawLine in File.ReadAllLines(path))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#') || !line.Contains('='))
            {
                continue;
            }

            var parts = line.Split('=', 2);
            values[parts[0].Trim()] = parts[1].Trim().Trim('"', '\'');
        }

        return values;
    }
}
