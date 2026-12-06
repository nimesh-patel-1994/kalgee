namespace Kalgee.Application.Imports;

/// <summary>
/// Hands a job that is <c>validating</c> or <c>confirming</c> to the background worker. Only the id travels: company and user are
/// read from the job, so a job found again after a restart runs the same way.
/// </summary>
public interface IImportDispatcher
{
    ValueTask DispatchAsync(Guid jobId, CancellationToken cancellationToken);
}
