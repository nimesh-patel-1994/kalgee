using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Domain.Files;
using Kalgee.Domain.Products;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Products;

/// <summary>The ordered images of a product (TS-016 step 7, REQ-126): the first is the main image.</summary>
public sealed class ProductImageService
{
    private readonly IAppDbContext _db;
    private readonly ProductQueryService _query;

    public ProductImageService(IAppDbContext db, ProductQueryService query)
    {
        _db = db;
        _query = query;
    }

    /// <summary>
    /// Sets the whole list. Each file must be an own product image that no other product shows; a file of another company is "not
    /// found". The product's version moves, so two people editing the images cannot overwrite each other.
    /// </summary>
    public async Task<ProductDto> SetAsync(Guid productId, ProductImagesUpdateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var product = await _db.Products.FirstOrDefaultAsync(p => p.Id == productId, cancellationToken) ?? throw new NotFoundException();
        RowVersion.Ensure(product, request.Version);
        var fileIds = request.FileIds;
        var own = await _db.Files.AsNoTracking()
            .CountAsync(f => fileIds.Contains(f.Id) && f.Purpose == StoredFile.PurposeProductImage, cancellationToken);
        if (own != fileIds.Count)
        {
            throw new NotFoundException();
        }

        if (await _db.ProductImages.AnyAsync(i => fileIds.Contains(i.FileId) && i.ProductId != productId, cancellationToken))
        {
            throw new ConflictException(ProductProblemCodes.ImageInUse, "An image is already used by another product.");
        }

        var current = await _db.ProductImages.Where(i => i.ProductId == productId).ToListAsync(cancellationToken);
        _db.ProductImages.RemoveRange(current.Where(i => !fileIds.Contains(i.FileId)));
        for (var order = 0; order < fileIds.Count; order++)
        {
            if (current.FirstOrDefault(i => i.FileId == fileIds[order]) is { } kept)
            {
                kept.SortOrder = order;
            }
            else
            {
                _db.ProductImages.Add(new ProductImage(product.CompanyId, productId, fileIds[order], order));
            }
        }

        // The row itself is saved too, so that its version moves with the list.
        _db.Entry(product).Property(p => p.UpdatedAt).IsModified = true;
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex is not DbUpdateConcurrencyException && UniqueViolationRetry.IsUniqueViolation(ex))
        {
            // Another product took the file meanwhile; the unique index of the company's files is the real guard.
            throw new ConflictException(ProductProblemCodes.ImageInUse, "An image is already used by another product.");
        }

        return await _query.GetAsync(productId, cancellationToken);
    }
}
