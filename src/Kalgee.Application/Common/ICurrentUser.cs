using Kalgee.Domain.Users;

namespace Kalgee.Application.Common;

/// <summary>The signed-in user of the current request (<c>sub</c>, <c>sid</c> and <c>rk</c> claims). Null for anonymous requests.</summary>
public interface ICurrentUser
{
    Guid? UserId { get; }

    Guid? SessionId { get; }

    RoleKind? RoleKind { get; }
}
