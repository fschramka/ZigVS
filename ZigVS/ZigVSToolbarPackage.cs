namespace ZigVS
{
    using Microsoft.VisualStudio;
    using Microsoft.VisualStudio.Shell;
    using System;
    using System.Runtime.InteropServices;
    using System.Threading;
    using Task = System.Threading.Tasks.Task;

#nullable enable

    [Guid(c_PackageGuidString)]
    [PackageRegistration(UseManagedResourcesOnly = true, AllowsBackgroundLoading = true)]
    [ProvideAutoLoad(VSConstants.UICONTEXT.ShellInitialized_string, PackageAutoLoadFlags.BackgroundLoad)]
    public sealed class ZigVSToolbarPackage : AsyncPackage
    {
        public const string c_PackageGuidString = "4cd9b562-f866-4145-842f-4109fdc69141";

        protected override async Task InitializeAsync(CancellationToken cancellationToken, IProgress<ServiceProgressData> progress)
        {
            await base.InitializeAsync(cancellationToken, progress);
            await JoinableTaskFactory.SwitchToMainThreadAsync(cancellationToken);

            if (ZigWorkspaceContext.Mode != ZigWorkspaceMode.Folder)
            {
                FolderModeToolbar.ShowDropdowns(false);
            }
        }
    }
}
