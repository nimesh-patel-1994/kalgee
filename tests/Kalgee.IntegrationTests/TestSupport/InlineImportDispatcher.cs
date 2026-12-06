using Kalgee.Application.Imports;
using Kalgee.Infrastructure.Imports;

namespace Kalgee.IntegrationTests.TestSupport;

/// <summary>
/// Runs an import job inside the request that dispatched it, so that a test finds it done. <see cref="Held"/> leaves the job running,
/// as it is when the process stops before the worker takes it. The real worker runs in the contract test.
/// </summary>
public sealed class InlineImportDispatcher : IImportDispatcher
{
    private readonly ImportRunner _runner;
    private readonly ImportSwitch _switch;

    public InlineImportDispatcher(ImportRunner runner, ImportSwitch @switch)
    {
        _runner = runner;
        _switch = @switch;
    }

    public async ValueTask DispatchAsync(Guid jobId, CancellationToken cancellationToken)
    {
        if (!_switch.Held)
        {
            await _runner.RunAsync(jobId, cancellationToken);
        }
    }
}

public sealed class ImportSwitch
{
    public bool Held { get; set; }
}
