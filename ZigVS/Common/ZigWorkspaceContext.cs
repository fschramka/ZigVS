namespace ZigVS
{
    using Microsoft.VisualStudio;
    using Microsoft.VisualStudio.ComponentModelHost;
    using Microsoft.VisualStudio.Shell;
    using Microsoft.VisualStudio.Shell.Interop;
    using Microsoft.VisualStudio.Threading;
    using Microsoft.VisualStudio.Workspace.VSIntegration.Contracts;
    using System;
    using System.Threading;
    using System.Threading.Tasks;
    using ZigVS.CoreCompatibility.Build;
    using ZigVS.Test;
    using Task = System.Threading.Tasks.Task;

#nullable enable

    internal enum ZigWorkspaceMode
    {
        None = 0,
        Project = 1,
        Folder = 2
    }

    internal static class ZigWorkspaceContext
    {
        internal const string c_UIContextGuidString = "caca3109-a626-4705-a6a4-79bd641b7c22";

        static readonly Guid s_UIContextGuid = new Guid(c_UIContextGuidString);
        static readonly SolutionEventSink s_SolutionEventSink = new SolutionEventSink();

        static int s_mode;
        static int s_refreshPending;
        static int s_generation;
        static bool s_subscribed;

        internal static event EventHandler? Changed;

        internal static ZigWorkspaceMode Mode => (ZigWorkspaceMode)Volatile.Read(ref s_mode);

        internal static bool IsActive => Mode != ZigWorkspaceMode.None;

        internal static void Refresh()
        {
            if (Interlocked.Exchange(ref s_refreshPending, 1) == 0)
            {
                Common.ZigVSThreadHelper.JoinableTaskFactory.RunAsync(EvaluateAsync).FileAndForget("zigvs/workspacecontext/refresh");
            }
        }

        internal static void ShowWhenActive(object i_senderObject, EventArgs i_EventArgs)
        {
            if (i_senderObject is OleMenuCommand l_OleMenuCommand)
            {
                bool l_isActive = IsActive;
                l_OleMenuCommand.Visible = l_isActive;
                l_OleMenuCommand.Enabled = l_isActive;
            }
        }

        static async Task EvaluateAsync()
        {
            await TaskScheduler.Default;
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();

            Volatile.Write(ref s_refreshPending, 0);
            Subscribe();

            int l_generation = ++s_generation;
            ZigWorkspaceMode l_Mode = ZigWorkspaceMode.None;

            if (ServiceProvider.GlobalProvider.GetService(typeof(SVsSolution)) is IVsSolution l_IVsSolution)
            {
                if (IsInOpenFolderMode(l_IVsSolution))
                {
                    string? l_folderPath = GetOpenFolderPath(l_IVsSolution);

                    await TaskScheduler.Default;
                    bool l_hasBuildFile = ZigWorkspaceProbe.HasBuildFile(l_folderPath);
                    await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();

                    if (l_hasBuildFile)
                    {
                        l_Mode = ZigWorkspaceMode.Folder;
                    }
                }
                else if (HasZigProject(l_IVsSolution))
                {
                    l_Mode = ZigWorkspaceMode.Project;
                }
            }

            if (l_generation == s_generation)
            {
                Apply(l_Mode);
                FolderModeToolbar.ShowDropdowns(l_Mode == ZigWorkspaceMode.Folder);
            }
        }

        static void Subscribe()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (s_subscribed)
            {
                return;
            }

            s_subscribed = true;

            if (ServiceProvider.GlobalProvider.GetService(typeof(SVsSolution)) is IVsSolution l_IVsSolution)
            {
                l_IVsSolution.AdviseSolutionEvents(s_SolutionEventSink, out _);
            }

            var l_IVsFolderWorkspaceService = Utilities.GetRequiredService<SComponentModel, IComponentModel>()?.GetService<IVsFolderWorkspaceService>();
            if (l_IVsFolderWorkspaceService != null)
            {
                l_IVsFolderWorkspaceService.OnActiveWorkspaceChanged += OnActiveWorkspaceChangedAsync;
            }

            UIContext.FromUIContextGuid(VSConstants.UICONTEXT.FolderOpened_guid).UIContextChanged += (s, e) => Refresh();
        }

        static Task OnActiveWorkspaceChangedAsync(object? i_senderObject, EventArgs i_EventArgs)
        {
            Refresh();
            return Task.CompletedTask;
        }

        static bool IsInOpenFolderMode(IVsSolution i_IVsSolution)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            return ErrorHandler.Succeeded(i_IVsSolution.GetProperty((int)__VSPROPID7.VSPROPID_IsInOpenFolderMode, out object l_valueObject))
                && l_valueObject is bool l_isInOpenFolderMode
                && l_isInOpenFolderMode;
        }

        static string? GetOpenFolderPath(IVsSolution i_IVsSolution)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            string? l_workspaceLocation = FolderModeWorkspace.Current()?.Location;
            if (!string.IsNullOrEmpty(l_workspaceLocation))
            {
                return l_workspaceLocation;
            }

            return ErrorHandler.Succeeded(i_IVsSolution.GetSolutionInfo(out string l_solutionDirectory, out _, out _))
                ? l_solutionDirectory
                : null;
        }

        static bool HasZigProject(IVsSolution i_IVsSolution)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            Guid l_projectTypeGuid = Guid.Empty;
            if (ErrorHandler.Failed(i_IVsSolution.GetProjectEnum((uint)__VSENUMPROJFLAGS.EPF_LOADEDINSOLUTION, ref l_projectTypeGuid, out IEnumHierarchies l_IEnumHierarchies))
                || l_IEnumHierarchies == null)
            {
                return false;
            }

            var l_IVsHierarchyArray = new IVsHierarchy[1];
            while (l_IEnumHierarchies.Next(1, l_IVsHierarchyArray, out uint l_fetched) == VSConstants.S_OK && l_fetched == 1)
            {
                if (l_IVsHierarchyArray[0] != null && l_IVsHierarchyArray[0].IsZigProject())
                {
                    return true;
                }
            }

            return false;
        }

        static void Apply(ZigWorkspaceMode i_Mode)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (i_Mode == Mode)
            {
                return;
            }

            Volatile.Write(ref s_mode, (int)i_Mode);

            if (ServiceProvider.GlobalProvider.GetService(typeof(SVsShellMonitorSelection)) is IVsMonitorSelection l_IVsMonitorSelection)
            {
                Guid l_uiContextGuid = s_UIContextGuid;
                if (ErrorHandler.Succeeded(l_IVsMonitorSelection.GetCmdUIContextCookie(ref l_uiContextGuid, out uint l_cookie)))
                {
                    l_IVsMonitorSelection.SetCmdUIContext(l_cookie, i_Mode != ZigWorkspaceMode.None ? 1 : 0);
                }
            }

            Changed?.Invoke(null, EventArgs.Empty);
        }

        sealed class SolutionEventSink : IVsSolutionEvents
        {
            public int OnAfterOpenSolution(object pUnkReserved, int fNewSolution)
            {
                Refresh();
                return VSConstants.S_OK;
            }

            public int OnAfterCloseSolution(object pUnkReserved)
            {
                Refresh();
                return VSConstants.S_OK;
            }

            public int OnAfterOpenProject(IVsHierarchy pHierarchy, int fAdded)
            {
                RefreshForOpenedProject(pHierarchy);
                return VSConstants.S_OK;
            }

            public int OnBeforeCloseProject(IVsHierarchy pHierarchy, int fRemoved)
            {
                RefreshForClosingProject();
                return VSConstants.S_OK;
            }

            public int OnAfterLoadProject(IVsHierarchy pStubHierarchy, IVsHierarchy pRealHierarchy)
            {
                RefreshForOpenedProject(pRealHierarchy);
                return VSConstants.S_OK;
            }

            public int OnBeforeUnloadProject(IVsHierarchy pRealHierarchy, IVsHierarchy pStubHierarchy)
            {
                RefreshForClosingProject();
                return VSConstants.S_OK;
            }

            static void RefreshForOpenedProject(IVsHierarchy i_IVsHierarchy)
            {
                if (Mode == ZigWorkspaceMode.None && i_IVsHierarchy != null && i_IVsHierarchy.IsZigProject())
                {
                    Refresh();
                }
            }

            static void RefreshForClosingProject()
            {
                if (Mode == ZigWorkspaceMode.Project)
                {
                    Refresh();
                }
            }

            public int OnBeforeCloseSolution(object pUnkReserved)
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                if (Mode == ZigWorkspaceMode.Folder)
                {
                    FolderModeToolbar.ShowDropdowns(false);
                }

                return VSConstants.S_OK;
            }

            public int OnQueryCloseProject(IVsHierarchy pHierarchy, int fRemoving, ref int pfCancel)
            {
                return VSConstants.S_OK;
            }

            public int OnQueryCloseSolution(object pUnkReserved, ref int pfCancel)
            {
                return VSConstants.S_OK;
            }

            public int OnQueryUnloadProject(IVsHierarchy pRealHierarchy, ref int pfCancel)
            {
                return VSConstants.S_OK;
            }
        }
    }
}
