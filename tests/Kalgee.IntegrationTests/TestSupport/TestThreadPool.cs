using System.Runtime.CompilerServices;

namespace Kalgee.IntegrationTests.TestSupport;

/// <summary>
/// Some tests hold requests on blocking gates and every test starts a whole API host. Spare thread pool threads keep the
/// continuations of new database connections from waiting for the pool to grow.
/// </summary>
internal static class TestThreadPool
{
    [ModuleInitializer]
    internal static void Initialise()
    {
        ThreadPool.GetMinThreads(out var workers, out var completion);
        ThreadPool.SetMinThreads(Math.Max(workers, 128), Math.Max(completion, 128));
    }
}
