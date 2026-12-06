namespace Kalgee.Domain.Tax;

/// <summary>An HSN heading offered by the search (TS-014 step 2). Products are checked by format, not against this list.</summary>
public sealed class HsnCode
{
    public Guid Id { get; init; } = Guid.CreateVersion7();

    public required Guid TaxSystemId { get; init; }

    public required string Code { get; init; }

    public required string Description { get; init; }
}
