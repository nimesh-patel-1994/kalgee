using Kalgee.Application.Common;

namespace Kalgee.IntegrationTests.TestSupport;

public sealed class FakeClock : IClock
{
    public DateTimeOffset UtcNow { get; set; } = new(2026, 11, 15, 10, 0, 0, TimeSpan.Zero);
}
