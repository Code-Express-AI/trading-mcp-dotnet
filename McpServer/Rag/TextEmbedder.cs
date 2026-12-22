using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Microsoft.ML.Tokenizers;

namespace TradingMcp.Rag;

// Turns text into 384 numbers with all-MiniLM-L6-v2, the same free model insurance-mcp-python uses, running on
// this machine with ONNX Runtime. The data generator's --embeddings-only step downloads the model into
// .cache/all-MiniLM-L6-v2 (model.onnx and vocab.txt).
// The model reads at most 256 tokens (about 190 words); anything after that is cut off.
// The same code is repeated in DataGenerator/Rag/TextEmbedder.cs. When_Rag_Code_Is_Repeated fails if the two
// give different vectors, because a note embedded one way and a question embedded another would quietly stop matching.
public sealed class TextEmbedder(string modelDirectory) : ITextEmbedder, IDisposable
{
    public const int Dimensions = 384;
    private const int MaxTokens = 256;

    private static readonly string ModelFolder = Path.Combine(".cache", "all-MiniLM-L6-v2");

    // The data generator downloads the model into .cache at the repository root, but `dotnet run --project McpServer`
    // starts the server in McpServer/. So look upwards from where the server starts: the first folder that has the
    // model, or else the one with the .env file (the repository root, where the model will go once it's downloaded).
    public static string FindModelDirectory(string startDirectory)
    {
        var folders = Ancestors(startDirectory).ToList();
        var root = folders.FirstOrDefault(folder => Directory.Exists(Path.Combine(folder, ModelFolder)))
                   ?? folders.FirstOrDefault(folder => File.Exists(Path.Combine(folder, ".env")))
                   ?? startDirectory;
        return Path.Combine(root, ModelFolder);
    }

    private static IEnumerable<string> Ancestors(string startDirectory)
    {
        for (var folder = new DirectoryInfo(startDirectory); folder is not null; folder = folder.Parent)
        {
            yield return folder.FullName;
        }
    }

    private readonly Lock _lock = new();
    private (BertTokenizer Tokenizer, InferenceSession Session)? _model;

    public bool IsModelDownloaded =>
        File.Exists(Path.Combine(modelDirectory, "model.onnx")) && File.Exists(Path.Combine(modelDirectory, "vocab.txt"));

    public float[] Embed(string text)
    {
        var (tokenizer, session) = LoadModel();

        // [CLS] text [SEP], cut to 256 tokens with [SEP] kept at the end.
        var ids = tokenizer.EncodeToIds(text);
        if (ids.Count > MaxTokens)
        {
            ids = [.. ids.Take(MaxTokens - 1), ids[^1]];
        }

        var count = ids.Count;
        int[] shape = [1, count];
        using var results = session.Run(
        [
            NamedOnnxValue.CreateFromTensor("input_ids", new DenseTensor<long>(ids.Select(id => (long)id).ToArray(), shape)),
            NamedOnnxValue.CreateFromTensor("attention_mask", new DenseTensor<long>(Enumerable.Repeat(1L, count).ToArray(), shape)),
            NamedOnnxValue.CreateFromTensor("token_type_ids", new DenseTensor<long>(new long[count], shape))
        ]);
        var tokenVectors = results.First(result => result.Name == "last_hidden_state").AsTensor<float>();

        // One vector for the whole text: the average of the token vectors, scaled to length 1.
        var vector = new float[Dimensions];
        for (var token = 0; token < count; token++)
        {
            for (var i = 0; i < Dimensions; i++)
            {
                vector[i] += tokenVectors[0, token, i] / count;
            }
        }

        var length = MathF.Sqrt(vector.Sum(value => value * value));
        return [.. vector.Select(value => value / length)];
    }

    // Loaded on first use, so the server starts without the model, and picks it up once it's downloaded.
    private (BertTokenizer Tokenizer, InferenceSession Session) LoadModel()
    {
        lock (_lock)
        {
            if (_model is null)
            {
                if (!IsModelDownloaded)
                {
                    throw new EmbeddingModelNotFoundException(modelDirectory);
                }

                _model = (BertTokenizer.Create(Path.Combine(modelDirectory, "vocab.txt")),
                          new InferenceSession(Path.Combine(modelDirectory, "model.onnx")));
            }

            return _model.Value;
        }
    }

    public void Dispose() => _model?.Session.Dispose();
}

public sealed class EmbeddingModelNotFoundException(string modelDirectory) : Exception(
    $"The embedding model isn't in {modelDirectory} yet. Run: dotnet run --project DataGenerator -- --embeddings-only");
