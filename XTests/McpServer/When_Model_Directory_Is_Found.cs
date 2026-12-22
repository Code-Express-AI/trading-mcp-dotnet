using TradingMcp.Rag;
using XTests.DataGenerator;

namespace XTests.McpServer;

// `dotnet run --project McpServer` starts the server in McpServer/, but the model is in .cache at the repository root.
public class When_Model_Directory_Is_Found
{
    private readonly TempDirectory _repository = new();

    [Fact]
    public void it_should_find_the_model_in_a_folder_above_the_one_the_server_starts_in()
    {
        var model = _repository.CreateSubdirectory(Path.Combine(".cache", "all-MiniLM-L6-v2"));

        Assert.Equal(model, TextEmbedder.FindModelDirectory(_repository.CreateSubdirectory("McpServer")));
    }

    [Fact]
    public void it_should_expect_the_model_next_to_the_env_file_before_it_is_downloaded()
    {
        _repository.WriteEnvFile("MCP_TOKEN=x");

        Assert.Equal(Path.Combine(_repository.Path, ".cache", "all-MiniLM-L6-v2"),
            TextEmbedder.FindModelDirectory(_repository.CreateSubdirectory("McpServer")));
    }
}
