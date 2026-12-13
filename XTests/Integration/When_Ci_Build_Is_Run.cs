namespace XTests.Integration;

// Locally, the integration tests are skipped when SQL Server isn't running, and the embedding tests when the
// model isn't downloaded. On CI that would hide a broken step behind a green build, so these tests fail there
// instead, with the reason.
[Trait("Category", "Integration")]
public class When_Ci_Build_Is_Run
{
    [Fact]
    public void it_should_have_a_database_for_the_integration_tests()
    {
        Assert.SkipWhen(Environment.GetEnvironmentVariable("CI") is null, "Only checked on CI.");

        Assert.True(IntegrationDatabase.SkipReason is null, IntegrationDatabase.SkipReason);
    }

    [Fact]
    public void it_should_have_the_embedding_model_for_the_embedding_tests()
    {
        Assert.SkipWhen(Environment.GetEnvironmentVariable("CI") is null, "Only checked on CI.");

        Assert.True(EmbeddingModel.SkipReason is null, EmbeddingModel.SkipReason);
    }
}
