using System.Security.Cryptography;

namespace TradingDataGenerator.Rag;

// Downloads all-MiniLM-L6-v2 from Hugging Face the first time, into .cache/all-MiniLM-L6-v2 (git-ignored).
// The revision is pinned, and each file is checked against its SHA-256, so everyone gets exactly the same model,
// and a changed or tampered file is refused rather than used.
internal static class ModelDownloader
{
    private const string Revision = "1110a243fdf4706b3f48f1d95db1a4f5529b4d41";
    private const string BaseUrl = $"https://huggingface.co/sentence-transformers/all-MiniLM-L6-v2/resolve/{Revision}/";

    private static readonly (string Name, string UrlPath, string Sha256)[] Files =
    [
        ("vocab.txt", "vocab.txt", "07eced375cec144d27c900241f3e339478dec958f92fddbc551f295c992038a3"),
        ("model.onnx", "onnx/model.onnx", "6fd5d72fe4589f189f8ebc006442dbb529bb7ce38f8082112682524616046452")
    ];

    public static async Task EnsureDownloadedAsync(string modelDirectory, TextWriter output)
    {
        Directory.CreateDirectory(modelDirectory);
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        foreach (var (name, urlPath, sha256) in Files)
        {
            var path = Path.Combine(modelDirectory, name);
            if (File.Exists(path) && await HashAsync(path) == sha256)
            {
                continue;
            }

            await DownloadAsync(http, BaseUrl + urlPath, path, output);
            var actual = await HashAsync(path);
            if (actual != sha256)
            {
                File.Delete(path);
                throw new ModelDownloadException(
                    $"The downloaded {name} doesn't match the expected file (SHA-256 {actual}). It was deleted. Try again.");
            }
        }
    }

    private static async Task DownloadAsync(HttpClient http, string url, string path, TextWriter output)
    {
        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength;
        var showProgress = total > 10_000_000;
        if (showProgress)
        {
            await output.WriteLineAsync($"Downloading the embedding model ({total / 1_000_000:N0} MB, only the first time)...");
        }

        await using var source = await response.Content.ReadAsStreamAsync();
        await using (var target = File.Create(path))
        {
            var buffer = new byte[81_920];
            long received = 0;
            var lastPercent = -1L;
            int read;
            while ((read = await source.ReadAsync(buffer)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read));
                received += read;
                var percent = total > 0 ? received * 100 / total.Value : 0;
                if (showProgress && percent / 10 > lastPercent / 10)
                {
                    lastPercent = percent;
                    await output.WriteLineAsync($"  {percent}%");
                }
            }
        }
    }

    private static async Task<string> HashAsync(string path)
    {
        await using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream));
    }
}

internal sealed class ModelDownloadException(string message) : Exception(message);
