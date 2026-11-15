namespace Kalgee.Application.Common.Idempotency;

/// <summary>Configuration section <c>Idempotency</c>.</summary>
public sealed class IdempotencyOptions
{
    public const string SectionName = "Idempotency";

    /// <summary>Keys are kept 7 days (covers a weekend offline exhibition in PH-6).</summary>
    public int RetentionDays { get; set; } = 7;
}
