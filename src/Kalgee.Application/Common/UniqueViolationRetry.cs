using System.Data.Common;

namespace Kalgee.Application.Common;

/// <summary>Repeats a write that lost a race for a unique index (a push token taken by a parallel request).</summary>
internal static class UniqueViolationRetry
{
    private const string UniqueViolation = "23505";
    private const int Attempts = 5;

    public static async Task RunAsync(Func<Task> write)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await write();
                return;
            }
            catch (Exception ex) when (attempt < Attempts && (ex as DbException ?? ex.InnerException as DbException)?.SqlState == UniqueViolation)
            {
                // The other request has committed: the next run sees its row.
            }
        }
    }
}
