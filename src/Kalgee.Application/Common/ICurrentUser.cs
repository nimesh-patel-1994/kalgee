namespace Kalgee.Application.Common;

/// <summary>The signed-in user of the current request (<c>sub</c> claim) and the device session (<c>sid</c> claim). Null for anonymous requests.</summary>
public interface ICurrentUser
{
    Guid? UserId { get; }

    Guid? SessionId { get; }
}
