namespace Kalgee.Application.Common;

/// <summary>
/// A background job of the in-process runner (TS-008 step 6). The runner holds the job's lock, gives every item its own scope, so
/// one failing item does not stop the others, and records the run. A job must be safe to repeat on the same day.
/// </summary>
public interface IScheduledJob
{
    string Name { get; }

    /// <summary>The ids of the records that may need work.</summary>
    Task<IReadOnlyList<Guid>> ListDueAsync(CancellationToken cancellationToken);

    /// <returns>True when something changed.</returns>
    Task<bool> ProcessAsync(Guid id, CancellationToken cancellationToken);
}
