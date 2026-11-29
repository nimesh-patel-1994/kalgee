using Kalgee.Application.Common.Errors;
using Kalgee.Domain.Common;

namespace Kalgee.Application.Common;

/// <summary>Edits send the <c>version</c> they read; a stale one is a 409. A write racing past this check fails on <c>xmin</c>.</summary>
public static class RowVersion
{
    public static void Ensure(Entity entity, long version)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (entity.Version != version)
        {
            throw new ConflictException("conflict-version", "The record was changed by someone else. Reload and try again.");
        }
    }
}
