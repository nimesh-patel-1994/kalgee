using FluentValidation;

using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Common.Paging;
using Kalgee.Domain.Masters;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Masters;

public static class BrandProblemCodes
{
    public const string BrandInUse = "brand-in-use";
    public const string BrandNameTaken = "brand-name-taken";
}

public record BrandWriteRequest
{
    public required string Name { get; init; }
}

public sealed record BrandUpdateRequest : BrandWriteRequest
{
    public required long Version { get; init; }
}

/// <summary>Contract schema <c>Brand</c>.</summary>
public sealed record BrandDto(Guid Id, string Name, long Version);

public sealed class BrandWriteRequestValidator : AbstractValidator<BrandWriteRequest>
{
    public BrandWriteRequestValidator()
    {
        RuleFor(r => r.Name).NotEmpty().MaximumLength(Brand.MaxNameLength);
    }
}

public sealed class BrandUpdateRequestValidator : AbstractValidator<BrandUpdateRequest>
{
    public BrandUpdateRequestValidator()
    {
        Include(new BrandWriteRequestValidator());
        RuleFor(r => r.Version).GreaterThanOrEqualTo(0);
    }
}

/// <summary>The brands of a company (TS-013 step 10).</summary>
public sealed class BrandService
{
    private readonly IAppDbContext _db;

    public BrandService(IAppDbContext db)
    {
        _db = db;
    }

    public async Task<PageResult<BrandDto>> ListAsync(int? page, int? pageSize, string? q, CancellationToken cancellationToken)
    {
        var request = PageRequest.Create(page, pageSize);
        var brands = Search(q);
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        var total = await brands.LongCountAsync(cancellationToken);
        var rows = await brands.OrderBy(b => b.Name.ToLower()).ThenBy(b => b.Id)
            .Skip(request.Skip).Take(request.PageSize)
            .ToListAsync(cancellationToken);
#pragma warning restore CA1304, CA1311, CA1862
        return PageResult<BrandDto>.From([.. rows.Select(ToDto)], request, total);
    }

    public async Task<BrandDto> CreateAsync(BrandWriteRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var brand = new Brand { Name = request.Name.Trim() };
        await ThrowIfNameTakenAsync(brand, cancellationToken);
        _db.Brands.Add(brand);
        await SaveAsync(brand, cancellationToken);
        return ToDto(brand);
    }

    public async Task<BrandDto> UpdateAsync(Guid brandId, BrandUpdateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var brand = await FindAsync(brandId, cancellationToken);
        RowVersion.Ensure(brand, request.Version);
        brand.Name = request.Name.Trim();
        await ThrowIfNameTakenAsync(brand, cancellationToken);
        await SaveAsync(brand, cancellationToken);
        return ToDto(brand);
    }

    /// <summary>Refused while a product uses the brand (TS-016 step 10).</summary>
    public async Task DeleteAsync(Guid brandId, CancellationToken cancellationToken)
    {
        var brand = await FindAsync(brandId, cancellationToken);
        await ThrowIfInUseAsync(brandId, cancellationToken);
        _db.Brands.Remove(brand);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex is not DbUpdateConcurrencyException)
        {
            // The foreign key of products is the real guard against a product made meanwhile.
            await ThrowIfInUseAsync(brandId, cancellationToken);
            throw;
        }
    }

    private async Task ThrowIfInUseAsync(Guid brandId, CancellationToken cancellationToken)
    {
        if (await _db.Products.AnyAsync(p => p.BrandId == brandId, cancellationToken))
        {
            throw new BusinessRuleException(BrandProblemCodes.BrandInUse, "A product uses this brand. Change or remove it on the product first.");
        }
    }

    /// <summary>The brands matching the <c>q</c> of the list; also what an export holds.</summary>
    internal IQueryable<Brand> Search(string? q)
    {
        var brands = _db.Brands.AsNoTracking();
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        return SearchTerm.Parse(q) is { } term ? brands.Where(b => b.Name.ToLower().Contains(term)) : brands;
#pragma warning restore CA1304, CA1311, CA1862
    }

    private static BrandDto ToDto(Brand brand) => new(brand.Id, brand.Name, brand.Version);

    private async Task<Brand> FindAsync(Guid brandId, CancellationToken cancellationToken) =>
        await _db.Brands.FirstOrDefaultAsync(b => b.Id == brandId, cancellationToken) ?? throw new NotFoundException();

    private async Task SaveAsync(Brand brand, CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex is not DbUpdateConcurrencyException)
        {
            // The unique index is the real guard against a name taken meanwhile.
            await ThrowIfNameTakenAsync(brand, cancellationToken);
            throw;
        }
    }

    private async Task ThrowIfNameTakenAsync(Brand brand, CancellationToken cancellationToken)
    {
#pragma warning disable CA1304, CA1311, CA1862 // translated to SQL lower()
        var name = brand.Name.ToLower();
        if (await _db.Brands.AnyAsync(b => b.Id != brand.Id && b.Name.ToLower() == name, cancellationToken))
#pragma warning restore CA1304, CA1311, CA1862
        {
            throw new ConflictException(BrandProblemCodes.BrandNameTaken, "A brand with this name already exists.");
        }
    }
}
