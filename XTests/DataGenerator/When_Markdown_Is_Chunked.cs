using TradingDataGenerator.Rag;
using XTests.Integration;

namespace XTests.DataGenerator;

public class When_Markdown_Is_Chunked
{
    // Ten "tokens" a word, so a chunk holds about 20 words and the tests stay short.
    private static int TenTokensAWord(string text) => text.Split((char[])[' ', '\n'], StringSplitOptions.RemoveEmptyEntries).Length * 10;

    private const string Report = """
        # Helix Pharma: outlook

        Helix Pharma makes generic medicines.

        ## Margins

        Analysts expect margins to improve next year.

        ## Risks

        The new health bill could cut prices.
        """;

    [Fact]
    public void it_should_split_at_the_headings_and_start_each_chunk_with_the_title_and_heading()
    {
        var chunks = MarkdownChunker.Split(Report, "fallback", TenTokensAWord);

        Assert.Equal(
            [
                new MarkdownChunk(1, "Helix Pharma: outlook", "Helix Pharma: outlook\n\nHelix Pharma makes generic medicines."),
                new MarkdownChunk(2, "Margins", "Helix Pharma: outlook > Margins\n\nAnalysts expect margins to improve next year."),
                new MarkdownChunk(3, "Risks", "Helix Pharma: outlook > Risks\n\nThe new health bill could cut prices.")
            ],
            chunks);
    }

    [Fact]
    public void it_should_use_the_fallback_title_when_the_document_has_none()
    {
        var chunk = Assert.Single(MarkdownChunker.Split("## Margins\n\nUp.", "helix-pharma", TenTokensAWord));

        Assert.Equal("helix-pharma > Margins\n\nUp.", chunk.Text);
    }

    [Fact]
    public void it_should_put_short_paragraphs_together_in_one_chunk()
    {
        var chunk = Assert.Single(MarkdownChunker.Split("# T\n\nOne two.\n\nThree four.", "fallback", TenTokensAWord));

        Assert.Equal("T\n\nOne two. Three four.", chunk.Text);
    }

    [Fact]
    public void it_should_keep_every_chunk_within_the_limit_and_lose_no_words()
    {
        var sentence = "Analysts expect margins at Helix Pharma to improve.";
        var longParagraph = string.Join(' ', Enumerable.Repeat(sentence, 12));
        var markdown = $"# T\n\n{longParagraph}\n\n{longParagraph}";

        var chunks = MarkdownChunker.Split(markdown, "fallback", TenTokensAWord);

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, chunk => Assert.True(TenTokensAWord(chunk.Text) <= MarkdownChunker.MaxTokens, chunk.Text));
        Assert.Equal(
            $"{longParagraph} {longParagraph}",
            string.Join(' ', chunks.Select(chunk => chunk.Text["T\n\n".Length..])));
    }

    [Fact]
    public void it_should_split_a_sentence_too_long_for_one_chunk_at_word_breaks()
    {
        var sentence = string.Join(' ', Enumerable.Range(1, 50).Select(i => $"word{i}"));

        var chunks = MarkdownChunker.Split($"# T\n\n{sentence}", "fallback", TenTokensAWord);

        Assert.All(chunks, chunk => Assert.True(TenTokensAWord(chunk.Text) <= MarkdownChunker.MaxTokens, chunk.Text));
        Assert.Equal(sentence, string.Join(' ', chunks.Select(chunk => chunk.Text["T\n\n".Length..])));
    }

    [EmbeddingFact]
    [Trait("Category", "Integration")]
    public void it_should_keep_every_chunk_within_what_the_model_reads()
    {
        using var embedder = new TextEmbedder(EmbeddingModel.Directory);
        var paragraph = string.Join(' ', Enumerable.Repeat("Analysts expect pharmaceutical margins to improve after the bill.", 30));

        var chunks = MarkdownChunker.Split($"# Helix Pharma\n\n## Margins\n\n{paragraph}", "fallback", embedder.CountTokens);

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, chunk => Assert.True(embedder.CountTokens(chunk.Text) <= MarkdownChunker.MaxTokens));
    }
}
