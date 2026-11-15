namespace Kalgee.Application.Common;

/// <summary>Source of server time (UTC). Tests replace it with a fake clock.</summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }
}
