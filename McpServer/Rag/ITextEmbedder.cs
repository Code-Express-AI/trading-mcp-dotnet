namespace TradingMcp.Rag;

public interface ITextEmbedder
{
    float[] Embed(string text);
}
