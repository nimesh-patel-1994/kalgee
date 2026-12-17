using System.Text.RegularExpressions;

using Serilog.Core;
using Serilog.Events;

namespace Kalgee.Infrastructure.Logging;

/// <summary>
/// The token of a shared invoice is part of its path, and the path is on every event of a request (SEC-BE-028): any text property
/// holding it is written with <c>***</c> instead.
/// </summary>
public sealed partial class ShareTokenRedaction : ILogEventEnricher
{
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        ArgumentNullException.ThrowIfNull(logEvent);
        List<LogEventProperty>? changed = null;
        foreach (var (name, value) in logEvent.Properties)
        {
            if (value is ScalarValue { Value: var raw } && raw?.ToString() is { } text && SharedToken().IsMatch(text))
            {
                (changed ??= []).Add(new LogEventProperty(name, new ScalarValue(SharedToken().Replace(text, "$1" + RedactionPolicy.Mask))));
            }
        }

        foreach (var property in changed ?? [])
        {
            logEvent.AddOrUpdateProperty(property);
        }
    }

    [GeneratedRegex(@"(/shared/invoices/)[^/?\s""]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SharedToken();
}
