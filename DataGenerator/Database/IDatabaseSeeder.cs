using TradingDataGenerator.Models;
using TradingDataGenerator.Rag;

namespace TradingDataGenerator.Database;

internal interface IDatabaseSeeder
{
    Task<bool> ContainsDataAsync();
    Task SeedAsync(GeneratedData data, bool clearExistingData);
    Task<IReadOnlyList<(int Id, string Text)>> GetTextsWithoutEmbeddingsAsync(EmbeddedTable table);
    Task SaveEmbeddingAsync(EmbeddedTable table, int id, float[] embedding);
    Task LoadMissingTextAsync(EmbeddedTable table, Func<string, int> countTokens);
}
