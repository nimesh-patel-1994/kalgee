using System.Security.Cryptography;

using Kalgee.Application.Access;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Domain.Access;
using Kalgee.Domain.Files;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Files;

/// <summary>Stores file contents under a key outside the web root (TS-003 step 10). Provider settings arrive in WB-1.2.4.</summary>
public interface IFileStorage
{
    Task SaveAsync(string key, ReadOnlyMemory<byte> content, CancellationToken cancellationToken);

    /// <returns>The content, or null when there is nothing under the key.</returns>
    Stream? OpenRead(string key);

    void Delete(string key);
}

/// <summary>Contract schema <c>FileRef</c>.</summary>
public sealed record FileRefDto(Guid Id, string Purpose, string ContentType, long SizeBytes)
{
    public string? OriginalName { get; init; }
}

public sealed record FileContent(Stream Content, string ContentType, string FileName);

/// <summary>Uploads and tenant-checked downloads (TS-003 step 10, SEC-BE-013). The type is read from the content, never from the name.</summary>
[AllowCrossTenantQuery("Platform files have no company; every query names the company it may read, null for platform files.")]
public sealed class FileService
{
    /// <summary>Largest image (every PH-1 purpose is an image).</summary>
    public const int MaxImageBytes = 2 * 1024 * 1024;

    private const int MaxNameLength = 255;

    private readonly IAppDbContext _db;
    private readonly ITenantContext _tenant;
    private readonly ICurrentUser _currentUser;
    private readonly IFileStorage _storage;
    private readonly PermissionService _permissions;
    private readonly ImageRenditionService _renditions;

    public FileService(
        IAppDbContext db, ITenantContext tenant, ICurrentUser currentUser, IFileStorage storage, PermissionService permissions, ImageRenditionService renditions)
    {
        _db = db;
        _tenant = tenant;
        _currentUser = currentUser;
        _storage = storage;
        _permissions = permissions;
        _renditions = renditions;
    }

    /// <summary>Reads at most the limit; a longer body is refused (413) without being read to the end.</summary>
    public static async Task<byte[]> ReadWithinLimitAsync(Stream content, CancellationToken cancellationToken, int maxBytes = MaxImageBytes)
    {
        ArgumentNullException.ThrowIfNull(content);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await content.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > maxBytes)
            {
                throw new PayloadTooLargeException(maxBytes);
            }

            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
        }

        return buffer.ToArray();
    }

    /// <summary>PNG, JPEG or WebP by the first bytes; null for anything else.</summary>
    public static string? DetectImageType(ReadOnlySpan<byte> content)
    {
        if (content.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]))
        {
            return "image/png";
        }

        if (content.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]))
        {
            return "image/jpeg";
        }

        return content.Length >= 12 && content[..4].SequenceEqual("RIFF"u8) && content[8..12].SequenceEqual("WEBP"u8) ? "image/webp" : null;
    }

    // shortcut(BE-015): no upload rate limit and no clean-up of files nothing refers to; upgrade before the PH-1 gate review.
    public async Task<FileRefDto> UploadAsync(string purpose, string originalName, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(originalName);
        // shortcut(BE-069): label-design (WB-1.4.3) is not accepted yet; upgrade with the label master, which adds the PDF type and its 5 MB limit.
        if (purpose is not (StoredFile.PurposeAvatar or StoredFile.PurposeCompanyLogo or StoredFile.PurposeProductImage))
        {
            throw new ValidationFailedException("purpose", "purpose must be avatar, company-logo or product-image.");
        }

        if (purpose == StoredFile.PurposeCompanyLogo && _currentUser.RoleKind is not (RoleKind.SuperAdmin or RoleKind.CompanyAdmin))
        {
            throw new ForbiddenException();
        }

        if (purpose == StoredFile.PurposeProductImage)
        {
            await EnsureMayUploadProductImageAsync(cancellationToken);
        }

        if (content.Length == 0)
        {
            throw new ValidationFailedException("file", "The file is empty.");
        }

        var contentType = DetectImageType(content.Span) ?? throw new UnsupportedFileTypeException("Only PNG, JPEG and WebP images are allowed.");
        // The original is kept as it came; the renditions are made from the image decoded once, and an unreadable image is refused before anything is stored.
        (byte[] Thumb, byte[] Medium)? renditions = purpose == StoredFile.PurposeProductImage ? _renditions.Create(content.ToArray()) : null;
        var companyId = _tenant.CompanyId;
        var id = StoredFile.NewId();
        var name = originalName[(originalName.LastIndexOfAny(['/', '\\']) + 1)..].Trim();
        name = name.Length == 0 ? "file" : name.Length > MaxNameLength ? name[^MaxNameLength..] : name;
        var file = new StoredFile
        {
            CompanyId = companyId,
            Purpose = purpose,
            ContentType = contentType,
            SizeBytes = content.Length,
            Sha256 = SHA256.HashData(content.Span),
            StorageKey = $"files/{companyId?.ToString("N") ?? "platform"}/{id:N}",
            OriginalName = name,
            HasRenditions = renditions is not null,
        };
        file.UseId(id);

        try
        {
            await _storage.SaveAsync(file.StorageKey, content, cancellationToken);
            if (renditions is { } made)
            {
                await _storage.SaveAsync(ImageRenditionService.KeyOf(file.StorageKey, ImageSize.Thumb), made.Thumb, cancellationToken);
                await _storage.SaveAsync(ImageRenditionService.KeyOf(file.StorageKey, ImageSize.Medium), made.Medium, cancellationToken);
            }

            _db.Files.Add(file);
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            _storage.Delete(file.StorageKey);
            foreach (var key in ImageRenditionService.RenditionKeys(file.StorageKey))
            {
                _storage.Delete(key);
            }

            throw;
        }

        return new FileRefDto(file.Id, file.Purpose, file.ContentType, file.SizeBytes) { OriginalName = file.OriginalName };
    }

    /// <summary>
    /// A company user reads the files of the own company and the platform file that is the company's logo; the Super Admin without
    /// a company reads platform files and the logo of any company. Anything else is "not found".
    /// </summary>
    public async Task<FileContent> OpenAsync(Guid fileId, string? size, CancellationToken cancellationToken)
    {
        var rendition = ParseSize(size);
        var companyId = _tenant.CompanyId;
        if (companyId is null && _currentUser.RoleKind != RoleKind.SuperAdmin)
        {
            throw new NotFoundException();
        }

        var platform = companyId is null;
        var file = await _db.Files.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(
                f => f.Id == fileId && (f.CompanyId == companyId
                    || (platform && f.Purpose == StoredFile.PurposeCompanyLogo)
                    || (f.CompanyId == null && f.Purpose == StoredFile.PurposeCompanyLogo && _db.Companies.Any(c => c.Id == companyId && c.LogoFileId == f.Id))),
                cancellationToken)
            ?? throw new NotFoundException();
        // A file without renditions answers every size with the original.
        var useRendition = rendition != ImageSize.Original && file.HasRenditions;
        var stream = _storage.OpenRead(useRendition ? ImageRenditionService.KeyOf(file.StorageKey, rendition) : file.StorageKey) ?? throw new NotFoundException();
        return new FileContent(stream, useRendition ? "image/webp" : file.ContentType, file.OriginalName);
    }

    private static ImageSize ParseSize(string? size) => size switch
    {
        null or "" or "original" => ImageSize.Original,
        "thumb" => ImageSize.Thumb,
        "medium" => ImageSize.Medium,
        _ => throw new ValidationFailedException("size", "size is original, thumb or medium."),
    };

    /// <summary>A product image is uploaded by someone who may create or edit products (SEC-BE-021).</summary>
    private async Task EnsureMayUploadProductImageAsync(CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId ?? throw new ForbiddenException();
        var permissions = (await _permissions.GetEffectiveAsync(userId, cancellationToken)).Permissions;
        if (!permissions.Contains(ModuleCatalogue.Products, PermissionAction.Create) && !permissions.Contains(ModuleCatalogue.Products, PermissionAction.Edit))
        {
            throw new ForbiddenException();
        }
    }

    /// <summary>True when the id is a photo (purpose avatar) of that company; null means the platform.</summary>
    public Task<bool> IsPhotoAsync(Guid fileId, Guid? companyId, CancellationToken cancellationToken) =>
        _db.Files.IgnoreQueryFilters().AnyAsync(f => f.Id == fileId && f.CompanyId == companyId && f.Purpose == StoredFile.PurposeAvatar, cancellationToken);
}
