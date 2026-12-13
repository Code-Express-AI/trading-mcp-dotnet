using System.Text.RegularExpressions;

namespace TradingDataGenerator.Rag;

// Splits a markdown document into chunks the model can read whole: it reads at most 256 tokens and ignores the rest.
// A compromise that holds up without being clever:
// 1. Split at the ## headings, so a chunk never mixes two topics.
// 2. Fill each chunk with whole paragraphs, up to MaxTokens counted with the model's own tokenizer. A paragraph that's
//    too long on its own is split at sentence ends, and a sentence that's too long on its own at word breaks.
// 3. Start every chunk with the document's title and the section's heading ("Title > Heading"), so a chunk that says
//    "they expect margins to improve" still says who "they" are. No overlap between chunks: the heading carries most of
//    what overlap would, and the rows stay easy to read.
internal static partial class MarkdownChunker
{
    // Below the model's 256, to leave room for [CLS], [SEP] and the tokenizer splitting words differently in context.
    public const int MaxTokens = 200;

    public static List<MarkdownChunk> Split(string markdown, string fallbackTitle, Func<string, int> countTokens)
    {
        var lines = markdown.ReplaceLineEndings("\n").Split('\n');
        var title = lines.FirstOrDefault(line => line.StartsWith("# "))?[2..].Trim() ?? fallbackTitle;

        var chunks = new List<MarkdownChunk>();
        foreach (var (heading, body) in Sections(lines, title))
        {
            var prefix = heading == title ? title : $"{title} > {heading}";
            foreach (var text in Pack(Paragraphs(body), prefix, countTokens))
            {
                chunks.Add(new MarkdownChunk(chunks.Count + 1, heading, text));
            }
        }

        return chunks;
    }

    // Text before the first ## heading belongs to a section headed by the title itself.
    private static IEnumerable<(string Heading, string Body)> Sections(string[] lines, string title)
    {
        var heading = title;
        var body = new List<string>();
        foreach (var line in lines)
        {
            if (line.StartsWith("# "))
            {
                continue;
            }

            if (line.StartsWith("## "))
            {
                yield return (heading, string.Join('\n', body));
                (heading, body) = (line[3..].Trim(), []);
                continue;
            }

            body.Add(line);
        }

        yield return (heading, string.Join('\n', body));
    }

    private static IEnumerable<string> Paragraphs(string body) =>
        BlankLines().Split(body).Select(paragraph => Whitespace().Replace(paragraph, " ").Trim()).Where(paragraph => paragraph.Length > 0);

    // Adds pieces to the current chunk while it fits, and breaks a piece that can never fit into smaller ones.
    private static IEnumerable<string> Pack(IEnumerable<string> pieces, string prefix, Func<string, int> countTokens)
    {
        var current = "";
        foreach (var piece in pieces)
        {
            var candidate = current.Length == 0 ? piece : $"{current} {piece}";
            if (countTokens($"{prefix}\n\n{candidate}") <= MaxTokens)
            {
                current = candidate;
                continue;
            }

            if (current.Length > 0)
            {
                yield return $"{prefix}\n\n{current}";
                current = "";
            }

            if (countTokens($"{prefix}\n\n{piece}") <= MaxTokens)
            {
                current = piece;
                continue;
            }

            var smaller = SentenceEnds().Split(piece);
            if (smaller.Length == 1)
            {
                smaller = piece.Split(' ');
            }

            if (smaller.Length == 1)
            {
                yield return $"{prefix}\n\n{piece}"; // one word longer than a chunk: nothing left to split
                continue;
            }

            foreach (var chunk in Pack(smaller, prefix, countTokens))
            {
                yield return chunk;
            }
        }

        if (current.Length > 0)
        {
            yield return $"{prefix}\n\n{current}";
        }
    }

    [GeneratedRegex(@"\n\s*\n")]
    private static partial Regex BlankLines();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"(?<=[.!?])\s+")]
    private static partial Regex SentenceEnds();
}

// Number counts from 1 in the order the chunks appear. Text starts with "Title > Heading" and is what gets embedded.
internal sealed record MarkdownChunk(int Number, string Heading, string Text);
