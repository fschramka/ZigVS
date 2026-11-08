namespace ZigVS
{
    using System;
    using System.Collections.Concurrent;
    using System.Text;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.VisualStudio;
    using Microsoft.VisualStudio.Shell;
    using Microsoft.VisualStudio.Shell.Interop;
    using ZigVS.CoreCompatibility;
    using Task = System.Threading.Tasks.Task;

    internal sealed class BuildOutputPane : IDiagnosticOutput
    {
        readonly IVsOutputWindowPane? m_IVsOutputWindowPane;
        readonly ConcurrentQueue<string> m_LineQueue = new ConcurrentQueue<string>();
        int m_flushScheduled;

        BuildOutputPane(IVsOutputWindowPane? i_IVsOutputWindowPane)
        {
            m_IVsOutputWindowPane = i_IVsOutputWindowPane;
        }

        public static BuildOutputPane Create()
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            IVsOutputWindowPane? l_IVsOutputWindowPane = null;
            if (ServiceProvider.GlobalProvider.GetService(typeof(SVsOutputWindow)) is IVsOutputWindow l_IVsOutputWindow)
            {
                Guid l_paneGuid = VSConstants.OutputWindowPaneGuid.BuildOutputPane_guid;
                if (ErrorHandler.Failed(l_IVsOutputWindow.GetPane(ref l_paneGuid, out l_IVsOutputWindowPane)))
                {
                    l_IVsOutputWindow.CreatePane(ref l_paneGuid, "Build", 1, 0);
                    l_IVsOutputWindow.GetPane(ref l_paneGuid, out l_IVsOutputWindowPane);
                }

                l_IVsOutputWindowPane?.Activate();
            }

            return new BuildOutputPane(l_IVsOutputWindowPane);
        }

        public void WriteLine(string i_message)
        {
            m_LineQueue.Enqueue(i_message);
            if (Interlocked.Exchange(ref m_flushScheduled, 1) == 0)
            {
                Common.ZigVSThreadHelper.JoinableTaskFactory.RunAsync(FlushAsync).FileAndForget("zigvs/foldermode/buildoutput");
            }
        }

        public async Task FlushAsync()
        {
            await Common.ZigVSThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            Interlocked.Exchange(ref m_flushScheduled, 0);

            var l_text = new StringBuilder();
            while (m_LineQueue.TryDequeue(out string? l_line))
            {
                l_text.AppendLine(l_line);
            }

            if (l_text.Length > 0)
            {
                m_IVsOutputWindowPane?.OutputString(l_text.ToString());
            }
        }
    }
}
