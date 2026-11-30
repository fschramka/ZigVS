namespace ZigVS
{
    using Microsoft.VisualStudio.Workspace.VSIntegration.UI;

#nullable enable

    [ExportNodeExtender(KnownViews.PhysicalTree)]
    internal sealed class ZigWorkspaceNodeExtender : INodeExtender
    {
        public IChildrenSource? ProvideChildren(WorkspaceVisualNodeBase parentNode)
        {
            return null;
        }

        public IWorkspaceCommandHandler? ProvideCommandHandler(WorkspaceVisualNodeBase parentNode)
        {
            if (parentNode.Parent == null)
            {
                ZigWorkspaceContext.Refresh();
            }

            return null;
        }
    }
}
