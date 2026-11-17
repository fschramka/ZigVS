namespace ZigVS
{
    using Microsoft.VisualStudio.ComponentModelHost;
    using Microsoft.VisualStudio.Shell;
    using Microsoft.VisualStudio.Workspace;
    using Microsoft.VisualStudio.Workspace.VSIntegration.Contracts;

    internal static class FolderModeWorkspace
    {
        internal static IWorkspace? Current()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            var l_IComponentModel = Utilities.GetRequiredService<SComponentModel, IComponentModel>();
            return l_IComponentModel?.GetService<IVsFolderWorkspaceService>()?.CurrentWorkspace;
        }
    }
}
