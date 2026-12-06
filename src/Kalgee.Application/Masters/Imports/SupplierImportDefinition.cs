using System.Globalization;

using FluentValidation;

using Kalgee.Application.Common;
using Kalgee.Application.Imports;
using Kalgee.Domain.Importing;
using Kalgee.Domain.Masters;
using Kalgee.Domain.Tax;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Masters.Imports;

/// <summary>
/// Suppliers by GSTIN when the row has one, else by name (TS-015 step 1). A column the file leaves out keeps what the record has; an
/// empty cell empties the field, except <c>paymentTermsDays</c> and <c>active</c>, which then keep their value (or the default).
/// </summary>
public sealed class SupplierImportDefinition : IImportDefinition
{
    private const string Name = "name";
    private const string GstinColumn = "gstin";
    private const string StateCode = "stateCode";
    private const string ContactPerson = "contactPerson";
    private const string Phone = "phone";
    private const string Email = "email";
    private const string AddressLine1 = "addressLine1";
    private const string AddressLine2 = "addressLine2";
    private const string City = "city";
    private const string Pincode = "pincode";
    private const string PaymentTermsDays = "paymentTermsDays";
    private const string Active = "active";

    private readonly IAppDbContext _db;
    private readonly SupplierService _suppliers;
    private readonly IValidator<SupplierWriteRequest> _validator;

    public SupplierImportDefinition(IAppDbContext db, SupplierService suppliers, IValidator<SupplierWriteRequest> validator)
    {
        _db = db;
        _suppliers = suppliers;
        _validator = validator;
    }

    public static IReadOnlyList<ImportColumn> ColumnList { get; } =
    [
        new(Name, true, "Supplier name, up to 200 characters"),
        new(GstinColumn, false, "GSTIN of a registered supplier"),
        new(StateCode, false, "Two-digit GST state code; required without a GSTIN"),
        new(ContactPerson, false, "Contact person"),
        new(Phone, false, "Phone number"),
        new(Email, false, "Email address"),
        new(AddressLine1, false, "Address line 1"),
        new(AddressLine2, false, "Address line 2"),
        new(City, false, "City"),
        new(Pincode, false, "6-digit pincode"),
        new(PaymentTermsDays, false, "Payment terms in days, 0 to 365"),
        new(Active, false, "yes or no; a new supplier is active"),
    ];

    public ImportEntity Entity => ImportEntity.Suppliers;

    public IReadOnlyList<ImportColumn> Columns => ColumnList;

    public IReadOnlyList<IReadOnlyList<string>> Examples { get; } =
    [
        ["Sample Traders", "", "24", "Test Person", "+919800000001", "accounts@example.test", "4 Sample Lane", "", "Test City", "380001", "30", "yes"],
        ["Sample Packaging", "", "27", "", "", "", "", "", "", "", "0", "yes"],
    ];

    public string? NaturalKey(ImportValues values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return values.Text(GstinColumn) is { } gstin ? "gstin:" + ImportDefinitionExtensions.Key(gstin)
            : values.Text(Name) is { } name ? "name:" + ImportDefinitionExtensions.Key(name)
            : null;
    }

    public string? ColumnOf(string problemCode) => problemCode switch
    {
        SupplierProblemCodes.SupplierNameTaken => Name,
        SupplierProblemCodes.SupplierGstinTaken => GstinColumn,
        _ => null,
    };

    public async Task<ImportOutcome> ApplyAsync(ImportValues values, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(values);
        var existing = await FindAsync(values, cancellationToken);
        var gstin = values.TextOr(GstinColumn, existing?.Gstin);
        // With a GSTIN the state comes from it, unless the row states one (which then has to agree).
        var state = values.Text(StateCode) ?? (gstin is null && !values.Has(StateCode) ? existing?.StateCode : null);
        var request = new SupplierWriteRequest
        {
            Name = values.Text(Name)!,
            Gstin = gstin,
            StateCode = state,
            ContactPerson = values.TextOr(ContactPerson, existing?.ContactPerson),
            Phone = values.TextOr(Phone, existing?.Phone),
            Email = values.TextOr(Email, existing?.Email),
            Address = new SupplierAddressDto
            {
                Line1 = values.TextOr(AddressLine1, existing?.AddressLine1),
                Line2 = values.TextOr(AddressLine2, existing?.AddressLine2),
                City = values.TextOr(City, existing?.City),
                Pincode = values.TextOr(Pincode, existing?.Pincode),
            },
            PaymentTermsDays = ParseTerms(values.Text(PaymentTermsDays)) ?? existing?.PaymentTermsDays ?? 0,
            Active = ParseActive(values.Text(Active)) ?? existing?.Active ?? true,
        };
        _validator.Validate(request, ColumnOfProperty);

        if (existing is null)
        {
            return new ImportOutcome(ImportRowAction.Create, (await _suppliers.CreateAsync(request, cancellationToken)).Id);
        }

        var wanted = new Supplier { Name = string.Empty, StateCode = string.Empty };
        SupplierService.Apply(wanted, request);
        if (Fields(wanted) == Fields(existing))
        {
            return new ImportOutcome(ImportRowAction.Unchanged, existing.Id);
        }

        await _suppliers.UpdateAsync(
            existing.Id,
            new SupplierUpdateRequest
            {
                Name = request.Name,
                Gstin = request.Gstin,
                StateCode = request.StateCode,
                ContactPerson = request.ContactPerson,
                Phone = request.Phone,
                Email = request.Email,
                Address = request.Address,
                PaymentTermsDays = request.PaymentTermsDays,
                Active = request.Active,
                Version = existing.Version,
            },
            cancellationToken);
        return new ImportOutcome(ImportRowAction.Update, existing.Id);
    }

    public Task<long> CountAsync(string? q, CancellationToken cancellationToken) => _suppliers.Search(q).LongCountAsync(cancellationToken);

    public async Task<IReadOnlyList<IReadOnlyList<string?>>> ExportAsync(string? q, CancellationToken cancellationToken)
    {
#pragma warning disable CA1304, CA1311 // translated to SQL lower()
        var suppliers = await _suppliers.Search(q).OrderBy(s => s.Name.ToLower()).ThenBy(s => s.Id).ToListAsync(cancellationToken);
#pragma warning restore CA1304, CA1311
        return [.. suppliers.Select(s => (IReadOnlyList<string?>)
        [
            s.Name, s.Gstin, s.StateCode, s.ContactPerson, s.Phone, s.Email, s.AddressLine1, s.AddressLine2, s.City, s.Pincode,
            s.PaymentTermsDays.ToString(CultureInfo.InvariantCulture), s.Active ? "yes" : "no",
        ])];
    }

    private static (string, string?, string?, string?, string?, string?, string?, string?, string?, string, int, bool) Fields(Supplier s) =>
        (s.Name, s.ContactPerson, s.Phone, s.Email, s.AddressLine1, s.AddressLine2, s.City, s.Pincode, s.Gstin, s.StateCode, s.PaymentTermsDays, s.Active);

    private static string ColumnOfProperty(string property) => property switch
    {
        "Address.Line1" => AddressLine1,
        "Address.Line2" => AddressLine2,
        "Address.City" => City,
        "Address.Pincode" => Pincode,
        _ => ImportDefinitionExtensions.CamelCase(property),
    };

    private static int? ParseTerms(string? text) => text is null ? null
        : int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var days)
            ? days
            : throw new ImportRowException(PaymentTermsDays, ImportProblemCodes.InvalidValue, "paymentTermsDays is a whole number of days.");

    private static bool? ParseActive(string? text) => ImportDefinitionExtensions.Key(text) switch
    {
        "" => null,
        "yes" or "true" or "1" => true,
        "no" or "false" or "0" => false,
        _ => throw new ImportRowException(Active, ImportProblemCodes.InvalidValue, "active is yes or no."),
    };

    private Task<Supplier?> FindAsync(ImportValues values, CancellationToken cancellationToken)
    {
        if (values.Text(GstinColumn) is { } text)
        {
            // An invalid GSTIN finds nothing here and is refused by the validator.
            var gstin = Gstin.Parse(text, out _)?.Value ?? text;
            return _db.Suppliers.AsNoTracking().FirstOrDefaultAsync(s => s.Gstin == gstin, cancellationToken);
        }

        var name = ImportDefinitionExtensions.Key(values.Text(Name));
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        return _db.Suppliers.AsNoTracking().FirstOrDefaultAsync(s => s.Name.ToLower() == name, cancellationToken);
#pragma warning restore CA1304, CA1311, CA1862
    }
}
