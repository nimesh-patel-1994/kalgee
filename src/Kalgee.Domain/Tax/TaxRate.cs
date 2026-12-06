namespace Kalgee.Domain.Tax;

/// <summary>A rate of a tax system with its parts (TS-014 step 1). Seeded reference data.</summary>
public sealed class TaxRate
{
    public Guid Id { get; init; } = Guid.CreateVersion7();

    public required Guid TaxSystemId { get; init; }

    public required string Code { get; init; }

    public required string Name { get; init; }

    public required decimal Rate { get; init; }

    /// <summary>JSON array of the contract's <c>TaxComponent</c>.</summary>
    public required string Components { get; init; }

    public required int SortOrder { get; init; }
}
