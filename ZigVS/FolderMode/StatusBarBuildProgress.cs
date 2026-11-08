namespace ZigVS
{
    using System.Threading.Tasks;
    using Microsoft.VisualStudio.Shell;
    using Microsoft.VisualStudio.Shell.Interop;
    using ZigVS.CoreCompatibility;
    using Task = System.Threading.Tasks.Task;

    internal sealed class StatusBarBuildProgress : IBuildProgress
    {
        readonly string m_labelString;
        uint m_cookie;
        bool m_animationRunning;

        public StatusBarBuildProgress(string i_labelString)
        {
            m_labelString = i_labelString;
        }

        public async Task ReportAsync(int i_percent)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (ServiceProvider.GlobalProvider.GetService(typeof(SVsStatusbar)) is IVsStatusbar l_IVsStatusbar)
            {
                if (!m_animationRunning)
                {
                    object l_icon = (short)Microsoft.VisualStudio.Shell.Interop.Constants.SBAI_Build;
                    l_IVsStatusbar.Animation(1, ref l_icon);
                    m_animationRunning = true;
                }

                l_IVsStatusbar.Progress(ref m_cookie, 1, m_labelString, (uint)i_percent, 100);
            }
        }

        public async Task CompleteAsync()
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            if (ServiceProvider.GlobalProvider.GetService(typeof(SVsStatusbar)) is IVsStatusbar l_IVsStatusbar)
            {
                if (m_animationRunning)
                {
                    object l_icon = (short)Microsoft.VisualStudio.Shell.Interop.Constants.SBAI_Build;
                    l_IVsStatusbar.Animation(0, ref l_icon);
                    m_animationRunning = false;
                }

                l_IVsStatusbar.Progress(ref m_cookie, 0, "", 0, 0);
            }
        }
    }
}
