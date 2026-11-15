using Kalgee.Infrastructure.Logging;

using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace Kalgee.UnitTests.Logging;

public sealed class RedactionPolicyTests
{
    private static readonly string[] MaskedNames = ["Password", "RefreshToken", "ApiKey", "Otp", "AuthorizationHeader", "CookieValue"];

    private sealed record SampleDto(string UserName, string Password, string RefreshToken, string ApiKey, string Otp, string AuthorizationHeader, string CookieValue, string City);

    private sealed class CaptureSink : ILogEventSink
    {
        public List<LogEvent> Events { get; } = [];

        public void Emit(LogEvent logEvent) => Events.Add(logEvent);
    }

    [Fact]
    [Trait("Scenario", "SEC-006")]
    public void Destructure_SensitiveProperties_AreMasked()
    {
        var sink = new CaptureSink();
        using var logger = new LoggerConfiguration().Destructure.With<RedactionPolicy>().WriteTo.Sink(sink).CreateLogger();

        logger.Information("Sample {@Dto}", new SampleDto("asha", "p@ss", "rt-123", "key-1", "123456", "Bearer x", "c=1", "Pune"));

        var rendered = ((StructureValue)sink.Events.Single().Properties["Dto"]).Properties.ToDictionary(p => p.Name, p => p.Value.ToString());
        Assert.Equal("\"asha\"", rendered["UserName"]);
        Assert.Equal("\"Pune\"", rendered["City"]);
        foreach (var name in MaskedNames)
        {
            Assert.Equal("\"***\"", rendered[name]);
        }
    }

    [Fact]
    public void Destructure_StringsAndCollections_AreLeftToSerilog()
    {
        var sink = new CaptureSink();
        using var logger = new LoggerConfiguration().Destructure.With<RedactionPolicy>().WriteTo.Sink(sink).CreateLogger();

        logger.Information("Values {@Text} {@List}", "plain", (int[])[1, 2]);

        Assert.Equal("\"plain\"", sink.Events.Single().Properties["Text"].ToString());
        Assert.IsType<SequenceValue>(sink.Events.Single().Properties["List"]);
    }
}
