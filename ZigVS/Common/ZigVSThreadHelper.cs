namespace ZigVS.Common
{
    using Microsoft.VisualStudio.Shell;
    using Microsoft.VisualStudio.Threading;

#nullable enable
    internal static class ZigVSThreadHelper
    {
        private static readonly JoinableTaskCollection s_Collection =
            ThreadHelper.JoinableTaskContext.CreateCollection();

        private static readonly System.Threading.CancellationTokenSource s_Shutdown =
            new System.Threading.CancellationTokenSource();

        public static JoinableTaskFactory JoinableTaskFactory { get; } =
            ThreadHelper.JoinableTaskContext.CreateFactory(s_Collection);

        public static System.Threading.CancellationToken ShutdownToken => s_Shutdown.Token;

        public static void JoinPendingWork()
        {
            s_Shutdown.Cancel();
            ThreadHelper.JoinableTaskFactory.Run(() => s_Collection.JoinTillEmptyAsync());
        }
    }
}
