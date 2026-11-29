namespace Kalgee.Domain.Common;

/// <summary>An entity whose audit columns the persistence layer writes.</summary>
public interface IStampable : IAudited
{
    /// <summary>Called by the persistence layer only.</summary>
    void Stamp(DateTimeOffset now, Guid? userId, bool isNew);
}
