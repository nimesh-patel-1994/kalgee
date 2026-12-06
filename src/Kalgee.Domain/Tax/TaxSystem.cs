namespace Kalgee.Domain.Tax;

/// <summary>A tax system of a country (TS-014 step 1). Seeded reference data, never written by the API.</summary>
public sealed class TaxSystem
{
    /// <summary>The system of India, and the one a company uses until another country is added.</summary>
    public const string IndiaGst = "IN-GST";

    public const int MaxCodeLength = 20;

    public Guid Id { get; init; } = Guid.CreateVersion7();

    public required string Code { get; init; }

    public required string Name { get; init; }

    public required string CountryCode { get; init; }

    public required string Currency { get; init; }
}
