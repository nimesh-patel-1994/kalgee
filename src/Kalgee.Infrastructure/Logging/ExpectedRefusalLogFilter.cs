using Npgsql;

using Serilog.Events;

namespace Kalgee.Infrastructure.Logging;

/// <summary>
/// A write refused by a unique index or a foreign key is how a lost race is answered (409), but EF Core reports every failed save
/// at Error. Those events are dropped; a refusal that nothing translates still ends as a 500, which the exception handler logs.
/// </summary>
public static class ExpectedRefusalLogFilter
{
    private const string EntityFrameworkSource = "Microsoft.EntityFrameworkCore";

    public static bool IsExpectedRefusal(LogEvent logEvent)
    {
        ArgumentNullException.ThrowIfNull(logEvent);
        if (!logEvent.Properties.TryGetValue("SourceContext", out var source)
            || source is not ScalarValue { Value: string name }
            || !name.StartsWith(EntityFrameworkSource, StringComparison.Ordinal))
        {
            return false;
        }

        for (var cause = logEvent.Exception; cause is not null; cause = cause.InnerException)
        {
            if (cause is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation })
            {
                return true;
            }
        }

        return false;
    }
}
