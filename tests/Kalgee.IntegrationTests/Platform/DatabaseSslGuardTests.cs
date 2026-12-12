using Kalgee.Api.Startup;
using Kalgee.IntegrationTests.TestSupport;

using Microsoft.Extensions.Configuration;

namespace Kalgee.IntegrationTests.Platform;

/// <summary>SEC-002: outside Development the database connection has to require TLS.</summary>
public sealed class DatabaseSslGuardTests
{
    private const string Server = "Host=127.0.0.1;Port=1;Database=none;Username=none;Timeout=3;Pooling=false";

    [Theory]
    [Trait("Scenario", "SEC-002")]
    [InlineData("", false)]
    [InlineData(";SSL Mode=Disable", false)]
    [InlineData(";SSL Mode=Prefer", false)]
    [InlineData(";SSL Mode=Require", true)]
    [InlineData(";SSL Mode=VerifyCA", true)]
    [InlineData(";SSL Mode=VerifyFull", true)]
    public async Task Starting_AcceptsOnlyRequireOrStricter(string sslMode, bool accepted)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Default"] = Server + sslMode })
            .Build();

        var refusal = await Record.ExceptionAsync(() => new DatabaseSslGuard(configuration).StartingAsync(CancellationToken.None));

        Assert.Equal(accepted, refusal is null);
    }

    [Fact]
    [Trait("Scenario", "SEC-002")]
    public async Task Start_InProductionWithoutTls_Refuses()
    {
        await using var factory = new ApiFactory(Server, "Production", withTestModel: false) { KeepDatabaseSslGuard = true };

        var refusal = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());

        Assert.Contains("SSL Mode=Require", refusal.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("127.0.0.1", refusal.Message, StringComparison.Ordinal);
    }
}
