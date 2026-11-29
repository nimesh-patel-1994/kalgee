using System.Text.Json.Serialization;

using FluentValidation;

using Kalgee.Application.Auth;
using Kalgee.Application.Auth.Dtos;
using Kalgee.Application.Common;
using Kalgee.Application.Common.Errors;
using Kalgee.Application.Files;
using Kalgee.Application.Users;
using Kalgee.Domain.Users;

using Microsoft.EntityFrameworkCore;

namespace Kalgee.Application.Profile;

/// <summary>Contract schema <c>UpdateMeRequest</c>: a field left out stays as it is; <c>photoFileId</c> null removes the photo.</summary>
public sealed record UpdateMeRequest
{
    private Guid? _photoFileId;

    public required long Version { get; init; }

    public string? FullName { get; init; }

    public Guid? PhotoFileId
    {
        get => _photoFileId;
        set
        {
            _photoFileId = value;
            HasPhotoFileId = true;
        }
    }

    [JsonIgnore]
    public bool HasPhotoFileId { get; private set; }
}

public sealed class UpdateMeRequestValidator : AbstractValidator<UpdateMeRequest>
{
    public UpdateMeRequestValidator()
    {
        RuleFor(r => r.FullName).NotEmpty().MaximumLength(120).When(r => r.FullName is not null);
    }
}

/// <summary>The caller's own profile: name and photo only; email and mobile are managed by whoever manages the user (OQ-T4).</summary>
[AllowCrossTenantQuery("Reads and changes only the signed-in user's own row, which for the Super Admin has no company.")]
public sealed class ProfileService
{
    private readonly IAppDbContext _db;
    private readonly ICurrentUser _currentUser;
    private readonly FileService _files;
    private readonly ITenantContext _tenant;

    public ProfileService(IAppDbContext db, ICurrentUser currentUser, FileService files, ITenantContext tenant)
    {
        _db = db;
        _tenant = tenant;
        _currentUser = currentUser;
        _files = files;
    }

    public async Task<MeDto> GetAsync(CancellationToken cancellationToken) =>
        await BuildAsync(await FindSelfAsync(cancellationToken), cancellationToken);

    public async Task<MeDto> UpdateAsync(UpdateMeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await FindSelfAsync(cancellationToken);
        RowVersion.Ensure(user, request.Version);
        UserAccountService.ApplyContact(user, request.FullName, null, false, null);
        if (request.HasPhotoFileId && request.PhotoFileId != user.PhotoFileId)
        {
            // The company the upload used: the user's own; the Super Admin has none.
            if (request.PhotoFileId is { } photo && !await _files.IsPhotoAsync(photo, _tenant.CompanyId, cancellationToken))
            {
                throw new ValidationFailedException("photoFileId", "Upload the photo first.");
            }

            user.SetPhoto(request.PhotoFileId);
        }

        await _db.SaveChangesAsync(cancellationToken);
        return await BuildAsync(user, cancellationToken);
    }

    private async Task<MeDto> BuildAsync(User user, CancellationToken cancellationToken)
    {
        // A company in the request of a user who has none is a 'login as' session (TS-006).
        (Guid, DateTimeOffset)? actingAs = null;
        if (user.CompanyId is null && _tenant.CompanyId is { } companyId)
        {
            var sessionId = _currentUser.SessionId;
            var expiresAt = await _db.UserSessions.Where(s => s.Id == sessionId).Select(s => s.RefreshExpiresAt).FirstOrDefaultAsync(cancellationToken);
            actingAs = (companyId, expiresAt ?? default);
        }

        return await MeBuilder.BuildAsync(_db, user, cancellationToken, actingAs);
    }

    private async Task<User> FindSelfAsync(CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId;
        return await _db.Users.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw new UnauthenticatedException(AuthProblemCodes.Unauthenticated, "Sign in first.");
    }
}
