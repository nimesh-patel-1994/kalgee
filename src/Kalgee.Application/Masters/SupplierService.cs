using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Domain.Masters;
using Kalgee.Domain.Tax;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Masters;

/// <summary>The suppliers of a company (TS-013 step 11). The request is validated before it gets here, the GSTIN included.</summary>
public sealed class SupplierService
{
    private readonly IAppDbContext _db;

    public SupplierService(IAppDbContext db)
    {
        _db = db;
    }

    /// <summary>TS-013.Q6: by name; <c>q</c> matches the name or the start of the GSTIN.</summary>
    public async Task<PageResult<SupplierDto>> ListAsync(SupplierQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var page = PageRequest.Create(query.Page, query.PageSize);
        var suppliers = Search(query.Q);
        if (query.Active is { } active)
        {
            suppliers = suppliers.Where(s => s.Active == active);
        }

#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        var total = await suppliers.LongCountAsync(cancellationToken);
        var rows = await suppliers.OrderBy(s => s.Name.ToLower()).ThenBy(s => s.Id)
            .Skip(page.Skip).Take(page.PageSize)
            .ToListAsync(cancellationToken);
#pragma warning restore CA1304, CA1311, CA1862
        return PageResult<SupplierDto>.From([.. rows.Select(ToDto)], page, total);
    }

    /// <summary>The suppliers matching the <c>q</c> of the list, active or not; also what an export holds.</summary>
    internal IQueryable<Supplier> Search(string? q)
    {
        var suppliers = _db.Suppliers.AsNoTracking();
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        return SearchTerm.Parse(q) is { } term
            ? suppliers.Where(s => s.Name.ToLower().Contains(term) || s.Gstin!.ToLower().StartsWith(term))
            : suppliers;
#pragma warning restore CA1304, CA1311, CA1862
    }

    public async Task<SupplierDto> GetAsync(Guid supplierId, CancellationToken cancellationToken) =>
        ToDto(await FindAsync(supplierId, cancellationToken));

    public async Task<SupplierDto> CreateAsync(SupplierWriteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var supplier = new Supplier { Name = string.Empty, StateCode = string.Empty };
        Apply(supplier, request);
        await ThrowIfTakenAsync(supplier, cancellationToken);
        _db.Suppliers.Add(supplier);
        await SaveAsync(supplier, cancellationToken);
        return ToDto(supplier);
    }

    public async Task<SupplierDto> UpdateAsync(Guid supplierId, SupplierUpdateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var supplier = await FindAsync(supplierId, cancellationToken);
        RowVersion.Ensure(supplier, request.Version);
        Apply(supplier, request);
        await ThrowIfTakenAsync(supplier, cancellationToken);
        await SaveAsync(supplier, cancellationToken);
        return ToDto(supplier);
    }

    /// <summary>The record a request describes: normalised text, and the state of the GSTIN when there is one.</summary>
    internal static void Apply(Supplier supplier, SupplierWriteRequest request)
    {
        var gstin = request.Gstin.TrimToNull() is { } text
            ? Gstin.Parse(text, out _) ?? throw new ValidationFailedException("gstin", "Enter a valid GSTIN.")
            : null;
        supplier.Name = request.Name.Trim();
        supplier.ContactPerson = request.ContactPerson.TrimToNull();
        supplier.Phone = request.Phone.TrimToNull();
        supplier.Email = request.Email.TrimToNull();
        supplier.AddressLine1 = request.Address?.Line1.TrimToNull();
        supplier.AddressLine2 = request.Address?.Line2.TrimToNull();
        supplier.City = request.Address?.City.TrimToNull();
        supplier.Pincode = request.Address?.Pincode.TrimToNull();
        supplier.Gstin = gstin?.Value;
        supplier.StateCode = gstin?.StateCode ?? request.StateCode!;
        supplier.PaymentTermsDays = request.PaymentTermsDays;
        supplier.Active = request.Active;
    }

    private static SupplierDto ToDto(Supplier s) =>
        new(s.Id, s.Name, s.StateCode, GstStates.All.First(state => state.Code == s.StateCode).Name, s.Version)
        {
            ContactPerson = s.ContactPerson,
            Phone = s.Phone,
            Email = s.Email,
            Address = new SupplierAddressDto { Line1 = s.AddressLine1, Line2 = s.AddressLine2, City = s.City, Pincode = s.Pincode },
            Gstin = s.Gstin,
            PaymentTermsDays = s.PaymentTermsDays,
            Active = s.Active,
            Pan = Gstin.Parse(s.Gstin, out _)?.Pan,
            CreatedAt = s.CreatedAt,
        };

    private async Task<Supplier> FindAsync(Guid supplierId, CancellationToken cancellationToken) =>
        await _db.Suppliers.FirstOrDefaultAsync(s => s.Id == supplierId, cancellationToken) ?? throw new NotFoundException();

    private async Task SaveAsync(Supplier supplier, CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex is not DbUpdateConcurrencyException)
        {
            // The unique indexes are the real guard against a name or GSTIN taken meanwhile.
            await ThrowIfTakenAsync(supplier, cancellationToken);
            throw;
        }
    }

    private async Task ThrowIfTakenAsync(Supplier supplier, CancellationToken cancellationToken)
    {
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        var name = supplier.Name.ToLower();
        if (await _db.Suppliers.AnyAsync(s => s.Id != supplier.Id && s.Name.ToLower() == name, cancellationToken))
#pragma warning restore CA1304, CA1311, CA1862
        {
            throw new ConflictException(SupplierProblemCodes.SupplierNameTaken, "A supplier with this name already exists.");
        }

        if (supplier.Gstin is { } gstin && await _db.Suppliers.AnyAsync(s => s.Id != supplier.Id && s.Gstin == gstin, cancellationToken))
        {
            throw new ConflictException(SupplierProblemCodes.SupplierGstinTaken, "A supplier with this GSTIN already exists.");
        }
    }
}
