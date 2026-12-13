using XTests.Integration;
using GeneratorRedactor = TradingDataGenerator.Rag.Redactor;
using GeneratorEmbedder = TradingDataGenerator.Rag.TextEmbedder;
using ServerRedactor = TradingMcp.Rag.Redactor;
using ServerEmbedder = TradingMcp.Rag.TextEmbedder;

namespace XTests;

// The redaction and embedding code is repeated in DataGenerator/Rag and McpServer/Rag, on purpose. The data
// generator embeds the notes and the server embeds the question, so if the copies drift apart, searches quietly
// stop matching. These tests fail first.
public class When_Rag_Code_Is_Repeated
{
    private static readonly string[] SampleTexts =
    [
        "Annual KYC review. Passport P1234567 checked, expires 2031. DOB 06/14/1985. Contact +1 202-555-0143, giovanny.thompson@example.com.",
        "Call (202) 555-0143 or 202.555.0143. Passport 123456789. Born 1985-06-14.",
        "Source of funds: an inheritance from her late father's vineyard."
    ];

    public static TheoryData<string> Texts => [.. SampleTexts];

    [Theory]
    [MemberData(nameof(Texts))]
    public void it_should_redact_the_same_way_in_both_copies(string text)
    {
        Assert.Equal(ServerRedactor.Redact(text), GeneratorRedactor.Redact(text));
    }

    [EmbeddingFact]
    [Trait("Category", "Integration")]
    public void it_should_embed_the_same_way_in_both_copies()
    {
        using var server = new ServerEmbedder(EmbeddingModel.Directory);
        using var generator = new GeneratorEmbedder(EmbeddingModel.Directory);

        foreach (var text in SampleTexts)
        {
            Assert.Equal(server.Embed(text), generator.Embed(text));
        }
    }
}
