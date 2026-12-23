using Xunit;

namespace OpenGaussConnector.Tests
{

    public abstract class SyncOrAsyncTestBase : TestBase
    {
        protected bool IsAsync => SyncOrAsync == SyncOrAsync.Async;

        protected SyncOrAsync SyncOrAsync { get; }

        protected SyncOrAsyncTestBase(SyncOrAsync syncOrAsync) => SyncOrAsync = syncOrAsync;
    }

    public enum SyncOrAsync
    {
        Sync,
        Async
    }
}
