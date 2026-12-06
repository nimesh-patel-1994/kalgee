using FluentValidation;

using Kalgee.Application.Companies;
using Kalgee.Domain.Masters;
using Kalgee.Domain.Tax;

namespace Kalgee.Application.Masters;

// Shapes of the supplier operations in docs/api-contract.yaml.

public static class SupplierProblemCodes
{
    public const string SupplierNameTaken = "supplier-name-taken";
    public const string SupplierGstinTaken = "supplier-gstin-taken";
}

/// <summary>Contract schema <c>SupplierAddress</c>.</summary>
public sealed record SupplierAddressDto
{
    public string? Line1 { get; init; }

    public string? Line2 { get; init; }

    public string? City { get; init; }

    public string? Pincode { get; init; }
}

/// <summary>Contract schema <c>SupplierWrite</c>. An edit replaces the whole record: what is left out is emptied.</summary>
public record SupplierWriteRequest
{
    public required string Name { get; init; }

    public string? ContactPerson { get; init; }

    public string? Phone { get; init; }

    public string? Email { get; init; }

    public SupplierAddressDto? Address { get; init; }

    public string? Gstin { get; init; }

    /// <summary>Needed without a GSTIN; with one it is derived, and a different value is refused.</summary>
    public string? StateCode { get; init; }

    public int PaymentTermsDays { get; init; }

    public bool Active { get; init; } = true;
}

public sealed record SupplierUpdateRequest : SupplierWriteRequest
{
    public required long Version { get; init; }
}

/// <summary>Contract schema <c>Supplier</c>.</summary>
public sealed record SupplierDto(Guid Id, string Name, string StateCode, string StateName, long Version)
{
    public string? ContactPerson { get; init; }

    public string? Phone { get; init; }

    public string? Email { get; init; }

    public required SupplierAddressDto Address { get; init; }

    public string? Gstin { get; init; }

    public int PaymentTermsDays { get; init; }

    public bool Active { get; init; }

    /// <summary>From the GSTIN.</summary>
    public string? Pan { get; init; }

    public DateTimeOffset CreatedAt { get; init; }
}

public sealed record SupplierQuery(int? Page, int? PageSize, string? Q, bool? Active);

public sealed class SupplierWriteRequestValidator : AbstractValidator<SupplierWriteRequest>
{
    public SupplierWriteRequestValidator()
    {
        RuleFor(r => r.Name).NotEmpty().MaximumLength(Supplier.MaxNameLength);
        RuleFor(r => r.ContactPerson).MaximumLength(Supplier.MaxContactPersonLength);
        RuleFor(r => r.Phone).ValidPhone().When(r => !string.IsNullOrWhiteSpace(r.Phone));
        RuleFor(r => r.Email).ValidEmail().MaximumLength(Supplier.MaxEmailLength).When(r => !string.IsNullOrWhiteSpace(r.Email));
        RuleFor(r => r.Address!).SetValidator(new SupplierAddressValidator()).When(r => r.Address is not null);
        RuleFor(r => r.PaymentTermsDays).InclusiveBetween(0, Supplier.MaxPaymentTermsDays);
        RuleFor(r => r.Gstin).ValidGstin().When(r => !string.IsNullOrWhiteSpace(r.Gstin));
        // With a valid GSTIN the state is its own; a wrong GSTIN is reported on its field only.
        RuleFor(r => r.StateCode)
            .Must((r, state) => Domain.Tax.Gstin.Parse(r.Gstin, out _) is not { } gstin || state == gstin.StateCode)
            .WithMessage("The state differs from the state of the GSTIN.")
            .When(r => !string.IsNullOrWhiteSpace(r.Gstin) && !string.IsNullOrWhiteSpace(r.StateCode));
        RuleFor(r => r.StateCode)
            .Must(state => state is not null && GstStates.Exists(state))
            .WithMessage("Choose the state of the supplier.")
            .When(r => string.IsNullOrWhiteSpace(r.Gstin));
    }
}

public sealed class SupplierUpdateRequestValidator : AbstractValidator<SupplierUpdateRequest>
{
    public SupplierUpdateRequestValidator()
    {
        Include(new SupplierWriteRequestValidator());
        RuleFor(r => r.Version).GreaterThanOrEqualTo(0);
    }
}

public sealed class SupplierAddressValidator : AbstractValidator<SupplierAddressDto>
{
    public SupplierAddressValidator()
    {
        RuleFor(a => a.Line1).MaximumLength(Supplier.MaxAddressLineLength);
        RuleFor(a => a.Line2).MaximumLength(Supplier.MaxAddressLineLength);
        RuleFor(a => a.City).MaximumLength(Supplier.MaxCityLength);
        RuleFor(a => a.Pincode).Matches(@"^[1-9][0-9]{5}\z").WithMessage("Enter a 6-digit pincode.")
            .When(a => !string.IsNullOrWhiteSpace(a.Pincode));
    }
}
