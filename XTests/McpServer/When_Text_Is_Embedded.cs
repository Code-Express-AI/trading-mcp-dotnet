using TradingMcp.Rag;
using XTests.Integration;

namespace XTests.McpServer;

[Trait("Category", "Integration")]
public sealed class When_Text_Is_Embedded : IDisposable
{
    private readonly TextEmbedder _embedder = new(EmbeddingModel.Directory);

    public void Dispose() => _embedder.Dispose();

    // The first numbers fastembed gives for this sentence with the same model, in insurance-mcp-python.
    // A match means the tokenizer, the model and the averaging all work as they should.
    [EmbeddingFact]
    public void it_should_match_the_reference_vector_for_the_same_model()
    {
        var vector = _embedder.Embed("The client confirmed the source of funds.");

        float[] expectedStart = [-0.046909f, 0.074781f, -0.040312f, 0.000854f, 0.033066f, -0.048148f];
        Assert.Equal(TextEmbedder.Dimensions, vector.Length);
        Assert.All(expectedStart.Zip(vector), pair => Assert.Equal(pair.First, pair.Second, 0.001f));
    }

    [EmbeddingFact]
    public void it_should_return_a_vector_of_length_1()
    {
        var vector = _embedder.Embed("Passport checked.");

        Assert.Equal(1.0, Math.Sqrt(vector.Sum(value => (double)value * value)), 0.0001);
    }

    [EmbeddingFact]
    public void it_should_cut_off_text_longer_than_the_model_reads()
    {
        var vector = _embedder.Embed(string.Join(' ', Enumerable.Repeat("inheritance", 1000)));

        Assert.Equal(TextEmbedder.Dimensions, vector.Length);
    }

    [EmbeddingFact]
    public void it_should_place_notes_with_similar_meaning_closer_than_unrelated_ones()
    {
        var question = _embedder.Embed("Where did the client's money come from?");
        var related = _embedder.Embed("Source of funds: salary and an inheritance.");
        var unrelated = _embedder.Embed("Annual leave booked for the compliance team.");

        Assert.True(Similarity(question, related) > Similarity(question, unrelated));
    }

    [Fact]
    public void it_should_explain_how_to_download_the_model_when_it_is_missing()
    {
        using var embedder = new TextEmbedder(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString()));

        var exception = Assert.Throws<EmbeddingModelNotFoundException>(() => embedder.Embed("anything"));

        Assert.EndsWith("Run: dotnet run --project DataGenerator -- --embeddings-only", exception.Message);
    }

    private static float Similarity(float[] a, float[] b) => a.Zip(b).Sum(pair => pair.First * pair.Second);
}
