using System.Runtime.CompilerServices;

namespace XTests.Integration;

// The embedding model the data generator downloads into .cache/all-MiniLM-L6-v2. Without it, the embedding tests
// are skipped with the reason, not failed. On CI, When_Ci_Build_Is_Run fails instead.
internal static class EmbeddingModel
{
    public static string Directory => Path.Combine(IntegrationDatabase.RepositoryRootPath, ".cache", "all-MiniLM-L6-v2");

    public static string? SkipReason =>
        File.Exists(Path.Combine(Directory, "model.onnx")) && File.Exists(Path.Combine(Directory, "vocab.txt"))
            ? null
            : "The embedding model isn't downloaded, so the embedding tests were skipped. Run: dotnet run --project DataGenerator -- --embeddings-only";
}

// A [Fact] that's skipped, with the reason, when the embedding model isn't downloaded.
public sealed class EmbeddingFactAttribute : FactAttribute
{
    public EmbeddingFactAttribute([CallerFilePath] string? sourceFilePath = null, [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        Skip = EmbeddingModel.SkipReason;
    }
}
