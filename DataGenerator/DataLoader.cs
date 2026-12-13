using Microsoft.Data.SqlClient;
using TradingDataGenerator.Database;
using TradingDataGenerator.Generation;
using TradingDataGenerator.Rag;

namespace TradingDataGenerator;

// loadModel takes the model directory and returns the model's two functions. Tests pass a fake; by default it
// downloads the model if needed and loads it. embeddedTables defaults to EmbeddedTables.All; tests pass their own.
internal sealed class DataLoader(
    Func<string, IDatabaseSeeder> createSeeder,
    TextWriter output,
    TextWriter errorOutput,
    Func<string, Task<LoadedModel>>? loadModel = null,
    IReadOnlyList<EmbeddedTable>? embeddedTables = null)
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
        catch (InvalidOptionsException exception)
        {
            await errorOutput.WriteLineAsync(exception.Message);
            return ExitCodes.InvalidOptions;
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
        if (options.LocalDatabase is not null)
        {
            await DatabaseCreator.CreateIfMissingAsync(options.ConnectionString, options.LocalDatabase, output);
        }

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

            return await EmbedAsync(seeder, options.ModelDirectory);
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
            ? await EmbedAsync(seeder, options.ModelDirectory)
            : ExitCodes.Success;
    }

    // Loads any missing text, then fills every empty embedding, in the tables EmbeddedTables lists. The model is only
    // loaded if there's work to do.
    private async Task<int> EmbedAsync(IDatabaseSeeder seeder, string modelDirectory)
    {
        LoadedModel? model = null;
        foreach (var table in embeddedTables ?? EmbeddedTables.All)
        {
            if (table.LoadMissingText is not null)
            {
                model ??= await (loadModel ?? LoadModelAsync)(modelDirectory);
                await seeder.LoadMissingTextAsync(table, model.CountTokens);
            }

            var texts = await seeder.GetTextsWithoutEmbeddingsAsync(table);
            if (texts.Count == 0)
            {
                await output.WriteLineAsync($"All {table.Description} already have embeddings.");
                continue;
            }

            model ??= await (loadModel ?? LoadModelAsync)(modelDirectory);
            await output.WriteLineAsync($"Embedding {texts.Count:N0} {table.Description}...");
            foreach (var (id, text) in texts)
            {
                await seeder.SaveEmbeddingAsync(table, id, model.Embed(table.Redact ? Redactor.Redact(text) : text));
            }

            await output.WriteLineAsync($"Done. {texts.Count:N0} {table.Description} can now be searched by meaning.");
        }

        return ExitCodes.Success;
    }

    private async Task<LoadedModel> LoadModelAsync(string modelDirectory)
    {
        await ModelDownloader.EnsureDownloadedAsync(modelDirectory, output);
        var embedder = new TextEmbedder(modelDirectory);
        return new LoadedModel(embedder.Embed, embedder.CountTokens);
    }
}

internal sealed record LoadedModel(Func<string, float[]> Embed, Func<string, int> CountTokens);
