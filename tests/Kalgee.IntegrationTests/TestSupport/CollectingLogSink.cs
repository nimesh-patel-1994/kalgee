using System.Collections.Concurrent;

using Serilog.Core;
using Serilog.Events;

namespace Kalgee.IntegrationTests.TestSupport;

/// <summary>Keeps every log event as text (message, properties and exception) so tests can assert what must not be logged.</summary>
public sealed class CollectingLogSink : ILogEventSink
{
    private readonly ConcurrentQueue<string> _entries = new();
    private readonly ConcurrentQueue<string> _errors = new();

    public IReadOnlyCollection<string> Entries => _entries;

    /// <summary>The entries logged at Error or above.</summary>
    public IReadOnlyCollection<string> Errors => _errors;

    public void Emit(LogEvent logEvent)
    {
        ArgumentNullException.ThrowIfNull(logEvent);
        var properties = string.Join(' ', logEvent.Properties.Select(p => p.Value.ToString()));
        var entry = $"{logEvent.RenderMessage(System.Globalization.CultureInfo.InvariantCulture)} {properties} {logEvent.Exception}";
        _entries.Enqueue(entry);
        if (logEvent.Level >= LogEventLevel.Error)
        {
            _errors.Enqueue(entry);
        }
    }
}
