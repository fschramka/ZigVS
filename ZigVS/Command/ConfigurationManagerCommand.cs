namespace ZigVS.Command
{
    using Microsoft.VisualStudio.Shell;
    using Microsoft.VisualStudio.Workspace;
    using System;
    using System.ComponentModel.Design;
    using ZigVS.CoreCompatibility.Build;
    using Task = System.Threading.Tasks.Task;

#nullable enable

    internal sealed class ConfigurationManagerCommand
    {
        static ConfigurationManagerCommand? s_Instance = null;

        private ConfigurationManagerCommand(OleMenuCommandService? i_OleMenuCommandService)
        {
            if (i_OleMenuCommandService != null)
            {
                var l_OleMenuCommand = new OleMenuCommand(
                    Execute, new CommandID(CommandDefinition.s_CommandSetGuid, (int)CommandDefinition.CommandId.ConfigurationManager));
                l_OleMenuCommand.BeforeQueryStatus += BeforeQueryStatus;
                i_OleMenuCommandService.AddCommand(l_OleMenuCommand);
            }
        }

        public static Task InitializeAsync()
        {
            var l_OleMenuCommandService = ZigVSPackage.GetInstance().GetService<IMenuCommandService, OleMenuCommandService>();
            s_Instance = new ConfigurationManagerCommand(l_OleMenuCommandService);
            return Task.CompletedTask;
        }

        internal static void Show(IWorkspace i_IWorkspace)
        {
            ThreadHelper.ThrowIfNotOnUIThread();

            FolderModeConfigurationSet l_FolderModeConfigurationSet = FolderModeConfigurationStore.Load(i_IWorkspace.Location);
            var l_ConfigurationManagerDialog = new ConfigurationManagerDialog(l_FolderModeConfigurationSet);
            if (l_ConfigurationManagerDialog.ShowModal() == true)
            {
                FolderModeConfigurationStore.Save(i_IWorkspace.Location, l_ConfigurationManagerDialog.Result);
            }
        }

        private static void BeforeQueryStatus(object i_senderObject, EventArgs i_EventArgs)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (i_senderObject is OleMenuCommand l_OleMenuCommand)
            {
                bool l_isZigFolder = ZigWorkspaceContext.Mode == ZigWorkspaceMode.Folder;
                l_OleMenuCommand.Visible = l_isZigFolder;
                l_OleMenuCommand.Enabled = l_isZigFolder && !FolderModeBuildState.IsBuilding;
            }
        }

        private static void Execute(object i_senderObject, EventArgs i_EventArgs)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            IWorkspace? l_IWorkspace = FolderModeWorkspace.Current();
            if (l_IWorkspace != null && ZigWorkspaceContext.Mode == ZigWorkspaceMode.Folder && !FolderModeBuildState.IsBuilding)
            {
                Show(l_IWorkspace);
            }
        }
    }
}
