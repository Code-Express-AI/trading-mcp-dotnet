using Microsoft.Data.SqlClient;
using TradingDataGenerator.Database;
using TradingDataGenerator.Generation;
using TradingDataGenerator.Rag;

namespace TradingDataGenerator;

// loadEmbedder takes the model directory and returns the function that embeds a text. Tests pass a fake;
// by default it downloads the model if needed and loads it.
internal sealed class DataLoader(
    Func<string, IDatabaseSeeder> createSeeder,
    TextWriter output,
    TextWriter errorOutput,
    Func<string, Task<Func<string, float[]>>>? loadEmbedder = null)
{
    public async Task<int> RunAsync(string[] args, string? environmentConnectionString, string currentDirectory)
    {
        if (GeneratorOptions.IsHelpRequested(args))
        {
            await output.WriteLineAsync(GeneratorOptions.HelpText);
            return ExitCodes.Success;
        }

        GeneratorOptions options;
        try
        {
            options = GeneratorOptions.Parse(args, environmentConnectionString, DateTime.UtcNow.Date, currentDirectory);
        }
        catch (InvalidOptionsException exception)
        {
            await errorOutput.WriteLineAsync(exception.Message);
            return ExitCodes.InvalidOptions;
        }

        try
        {
            return await LoadAsync(options);
        }
        catch (SqlException exception)
        {
            await errorOutput.WriteLineAsync(DatabaseErrorMessages.Describe(exception, options.ConnectionString));
            return ExitCodes.DatabaseError;
        }
        catch (Exception exception) when (exception is HttpRequestException or ModelDownloadException or TaskCanceledException)
        {
            await errorOutput.WriteLineAsync(
                $"Couldn't download the embedding model: {exception.Message} Check your internet connection, then run the command again.");
            return ExitCodes.ModelDownloadFailed;
        }
    }

    private async Task<int> LoadAsync(GeneratorOptions options)
    {
        var seeder = createSeeder(options.ConnectionString);

        // Checked before generating, so a bad connection fails in seconds rather than after the data is built.
        var databaseContainsData = await seeder.ContainsDataAsync();
        if (options.Mode == LoadMode.EmbeddingsOnly)
        {
            if (!databaseContainsData)
            {
                await errorOutput.WriteLineAsync(
                    "There's no data to embed yet. Load it first: dotnet run --project DataGenerator");
                return ExitCodes.NoDataToEmbed;
            }

            return await EmbedKycNotesAsync(seeder, options.ModelDirectory);
        }

        if (databaseContainsData && !options.Reset)
        {
            await errorOutput.WriteLineAsync(
                "The database already contains data. Run again with --reset to delete it and load new data.");
            return ExitCodes.DatabaseAlreadyContainsData;
        }

        var data = SyntheticData.Generate(options);
        await seeder.SeedAsync(data, clearExistingData: databaseContainsData);
        return options.Mode == LoadMode.All
            ? await EmbedKycNotesAsync(seeder, options.ModelDirectory)
            : ExitCodes.Success;
    }

    // Embeds the redacted text, never the original, so a vector can't reveal a passport number either.
    private async Task<int> EmbedKycNotesAsync(IDatabaseSeeder seeder, string modelDirectory)
    {
        var notes = await seeder.GetKycNotesWithoutEmbeddingsAsync();
        if (notes.Count == 0)
        {
            await output.WriteLineAsync("Every KYC note already has an embedding.");
            return ExitCodes.Success;
        }

        var embed = await (loadEmbedder ?? LoadEmbedderAsync)(modelDirectory);
        await output.WriteLineAsync($"Embedding {notes.Count:N0} KYC notes...");
        foreach (var (kycNoteId, note) in notes)
        {
            await seeder.SaveEmbeddingAsync(kycNoteId, embed(Redactor.Redact(note)));
        }

        await output.WriteLineAsync($"Done. {notes.Count:N0} KYC notes can now be searched by meaning.");
        return ExitCodes.Success;
    }

    private async Task<Func<string, float[]>> LoadEmbedderAsync(string modelDirectory)
    {
        await ModelDownloader.EnsureDownloadedAsync(modelDirectory, output);
        return new TextEmbedder(modelDirectory).Embed;
    }
}
