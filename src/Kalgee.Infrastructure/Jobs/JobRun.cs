using Kalgee.Domain.Common;

namespace Kalgee.Infrastructure.Jobs;

/// <summary>One row of <c>job_runs</c> (TS-008 step 6).</summary>
public sealed class JobRun : Entity
{
    public required string Job { get; init; }

    public required DateTimeOffset StartedAt { get; init; }

    /// <summary>Null while running, or when the process stopped during the run.</summary>
    public DateTimeOffset? FinishedAt { get; set; }

    public bool Succeeded { get; set; }

    /// <summary>JSON: records looked at, changed and failed.</summary>
    public string? Counts { get; set; }

    /// <summary>Ids and error types only: exception messages can hold values.</summary>
    public string? Error { get; set; }
}
