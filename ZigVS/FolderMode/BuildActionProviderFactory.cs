namespace ZigVS
{
    using System;
    using System.Collections.Generic;
    using System.ComponentModel.Design;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.VisualStudio.Shell;
    using Microsoft.VisualStudio.Threading;
    using Microsoft.VisualStudio.Workspace;
    using Microsoft.VisualStudio.Workspace.Build;
    using Microsoft.VisualStudio.Workspace.Extensions.VS;
    using ZigVS.CoreCompatibility;
    using ZigVS.CoreCompatibility.Build;
    using ZigVS.CoreCompatibility.Processes;
    using Task = System.Threading.Tasks.Task;

    [ExportFileContextActionProvider(
        (FileContextActionProviderOptions)VsCommandActionProviderOptions.SupportVsCommands,
        c_ProviderTypeString,
        ProviderPriority.Normal,
        BuildContextTypes.BuildContextType,
        BuildContextTypes.RebuildContextType,
        BuildContextTypes.CleanContextType)]
    public sealed class BuildActionProviderFactory : IWorkspaceProviderFactory<IFileContextActionProvider>, IVsCommandActionProvider
    {
        const string c_ProviderTypeString = "{E83FB00A-3839-4F50-8A41-7269DF124983}";

        internal static readonly Guid s_BuildCommandGroupGuid = new Guid("16537f6e-cb14-44da-b087-d1387ce3bf57");

        static readonly IReadOnlyList<BuildCommand> s_BuildCommands = new[]
        {
            new BuildCommand(BuildContextTypes.BuildContextTypeGuid, 0x1000, FolderModeOperation.Build, "Building"),
            new BuildCommand(BuildContextTypes.RebuildContextTypeGuid, 0x1010, FolderModeOperation.Rebuild, "Rebuilding"),
            new BuildCommand(BuildContextTypes.CleanContextTypeGuid, 0x1020, FolderModeOperation.Clean, "Cleaning")
        };

        public IFileContextActionProvider CreateProvider(IWorkspace i_IWorkspace)
        {
            ZigWorkspaceContext.Refresh();
            return new BuildActionProvider();
        }

        public IReadOnlyCollection<CommandID> GetSupportedVsCommands()
        {
            return s_BuildCommands.Select(c => new CommandID(s_BuildCommandGroupGuid, (int)c.CommandId)).ToArray();
        }

        sealed class BuildCommand
        {
            public BuildCommand(Guid i_contextTypeGuid, uint i_commandId, FolderModeOperation i_Operation, string i_progressVerbString)
            {
                ContextTypeGuid = i_contextTypeGuid;
                CommandId = i_commandId;
                Operation = i_Operation;
                ProgressVerb = i_progressVerbString;
            }

            public Guid ContextTypeGuid { get; }

            public uint CommandId { get; }

            public FolderModeOperation Operation { get; }

            public string ProgressVerb { get; }
        }

        sealed class BuildActionProvider : IFileContextActionProvider
        {
            public Task<IReadOnlyList<IFileContextAction>> GetActionsAsync(string i_filePath, FileContext i_FileContext, CancellationToken i_CancellationToken)
            {
                BuildCommand? l_BuildCommand = s_BuildCommands.FirstOrDefault(c => c.ContextTypeGuid == i_FileContext.ContextType);
                IReadOnlyList<IFileContextAction> l_actions = i_FileContext.Context is ZigBuildContext l_ZigBuildContext && l_BuildCommand != null
                    ? new IFileContextAction[] { new BuildAction(i_FileContext, l_ZigBuildContext, l_BuildCommand) }
                    : Array.Empty<IFileContextAction>();
                return Task.FromResult(l_actions);
            }
        }

        sealed class BuildAction : IFileContextAction, IVsCommandItem
        {
            readonly ZigBuildContext m_ZigBuildContext;
            readonly BuildCommand m_BuildCommand;

            public BuildAction(FileContext i_FileContext, ZigBuildContext i_ZigBuildContext, BuildCommand i_BuildCommand)
            {
                Source = i_FileContext;
                m_ZigBuildContext = i_ZigBuildContext;
                m_BuildCommand = i_BuildCommand;
            }

            public Guid CommandGroup => s_BuildCommandGroupGuid;

            public uint CommandId => m_BuildCommand.CommandId;

            public string DisplayName => m_BuildCommand.Operation.ToString();

            public FileContext Source { get; }

            public async Task<IFileContextActionResult> ExecuteAsync(IProgress<IFileContextActionProgressUpdate> i_Progress, CancellationToken i_CancellationToken)
            {
                await FolderModeBuildState.BeginAsync();
                try
                {
                    return await RunAsync(i_CancellationToken);
                }
                finally
                {
                    await FolderModeBuildState.EndAsync();
                }
            }

            async Task<IFileContextActionResult> RunAsync(CancellationToken i_CancellationToken)
            {
                await TaskScheduler.Default;
                FolderModeConfiguration l_Configuration = Build.GetActiveConfiguration(m_ZigBuildContext.WorkspaceRoot);
                ProcessCommand? l_Command = await Build.CreateCommandAsync(
                    m_BuildCommand.Operation, m_ZigBuildContext.WorkingDirectory, l_Configuration);

                await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync(i_CancellationToken);
                BuildOutputPane l_BuildOutputPane = BuildOutputPane.Create();
                var l_StatusBarBuildProgress = new StatusBarBuildProgress(
                    m_BuildCommand.ProgressVerb + " " + m_ZigBuildContext.BuildFilePath + " (" + l_Configuration + ")");

                await BuildErrorList.ClearAsync();

                if (l_Command == null)
                {
                    l_BuildOutputPane.WriteLine("Could not load the ZigVS options.");
                    await l_BuildOutputPane.FlushAsync();
                    await l_StatusBarBuildProgress.CompleteAsync();
                    return new BuildProjectIncrementalResult(false, 0, 1, 0);
                }

                await TaskScheduler.Default;
                var l_FolderModeBuildRunner = new FolderModeBuildRunner(new ProcessRunner(), l_BuildOutputPane, l_StatusBarBuildProgress);
                FolderModeBuildResult l_FolderModeBuildResult = await l_FolderModeBuildRunner.RunAsync(new FolderModeBuildRequest
                {
                    Operation = m_BuildCommand.Operation,
                    Command = l_Command,
                    WorkingDirectory = m_ZigBuildContext.WorkingDirectory,
                    BuildFilePath = m_ZigBuildContext.BuildFilePath,
                    Configuration = l_Configuration
                }, i_CancellationToken);
                await l_BuildOutputPane.FlushAsync();
                await BuildErrorList.AddAsync(l_FolderModeBuildResult.Diagnostics);

                return new BuildProjectIncrementalResult(
                    l_FolderModeBuildResult.Success,
                    l_FolderModeBuildResult.Success ? 1 : 0,
                    l_FolderModeBuildResult.Success ? 0 : 1,
                    0);
            }
        }
    }
}
