namespace ZigVS
{
    using Microsoft.VisualStudio.Shell;
    using Microsoft.VisualStudio.Shell.Interop;
    using System.Threading;
    using Task = System.Threading.Tasks.Task;

    internal static class FolderModeBuildState
    {
        static int s_runningBuildCount;

        internal static bool IsBuilding => Volatile.Read(ref s_runningBuildCount) > 0;

        internal static async Task BeginAsync()
        {
            Interlocked.Increment(ref s_runningBuildCount);
            await RefreshCommandStateAsync();
        }

        internal static async Task EndAsync()
        {
            Interlocked.Decrement(ref s_runningBuildCount);
            await RefreshCommandStateAsync();
        }

        static async Task RefreshCommandStateAsync()
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (await AsyncServiceProvider.GlobalProvider.GetServiceAsync(typeof(SVsUIShell)) is IVsUIShell l_IVsUIShell)
            {
                l_IVsUIShell.UpdateCommandUI(0);
            }
        }
    }
}
