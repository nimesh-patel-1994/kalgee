using System.Threading.Channels;

using Kalgee.Application.Imports;

namespace Kalgee.Infrastructure.Imports;

/// <summary>
/// The in-process queue of the import worker. What it holds is lost with the process; the jobs stay running in the database and
/// are queued again at the next start.
/// </summary>
// shortcut(BE-046): one worker in the API process; upgrade to a separate worker when hosting is decided (SD-010).
public sealed class ChannelImportDispatcher : IImportDispatcher
{
    private readonly Channel<Guid> _channel = Channel.CreateUnbounded<Guid>();

    public ValueTask DispatchAsync(Guid jobId, CancellationToken cancellationToken) => _channel.Writer.WriteAsync(jobId, cancellationToken);

    public IAsyncEnumerable<Guid> ReadAllAsync(CancellationToken cancellationToken) => _channel.Reader.ReadAllAsync(cancellationToken);
}
