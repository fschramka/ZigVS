namespace ZigVS.Command
{
    using Microsoft.VisualStudio.Shell;
    using Microsoft.VisualStudio.Workspace;
    using System;
    using System.Collections.Generic;
    using System.ComponentModel.Design;
    using System.Linq;
    using System.Runtime.InteropServices;
    using ZigVS.CoreCompatibility.Build;
    using Task = System.Threading.Tasks.Task;

#nullable enable

    internal sealed class ConfigurationComboCommands
    {
        internal const string c_ConfigurationManagerEntry = "Configuration Manager...";

        static ConfigurationComboCommands? s_Instance = null;

        private ConfigurationComboCommands(OleMenuCommandService? i_OleMenuCommandService)
        {
            if (i_OleMenuCommandService != null)
            {
                AddCombo(
                    i_OleMenuCommandService,
                    CommandDefinition.CommandId.ConfigurationCombo,
                    CommandDefinition.CommandId.ConfigurationComboList,
                    s => s.Configurations,
                    s => s.ActiveConfiguration,
                    (s, v) => s.WithActiveConfiguration(v));

                AddCombo(
                    i_OleMenuCommandService,
                    CommandDefinition.CommandId.PlatformCombo,
                    CommandDefinition.CommandId.PlatformComboList,
                    s => s.Platforms,
                    s => s.ActivePlatform,
                    (s, v) => s.WithActivePlatform(v));
            }
        }

        public static Task InitializeAsync()
        {
            var l_OleMenuCommandService = ZigVSPackage.GetInstance().GetService<IMenuCommandService, OleMenuCommandService>();
            s_Instance = new ConfigurationComboCommands(l_OleMenuCommandService);
            return Task.CompletedTask;
        }

        private static void AddCombo(
            OleMenuCommandService i_OleMenuCommandService,
            CommandDefinition.CommandId i_ComboId,
            CommandDefinition.CommandId i_ListId,
            Func<FolderModeConfigurationSet, IReadOnlyList<string>> i_entries,
            Func<FolderModeConfigurationSet, string> i_active,
            Func<FolderModeConfigurationSet, string, FolderModeConfigurationSet> i_select)
        {
            var l_SelectionCombo = new SelectionCombo(i_entries, i_active, i_select);

            var l_ComboCommand = new OleMenuCommand(
                l_SelectionCombo.Execute, new CommandID(CommandDefinition.s_CommandSetGuid, (int)i_ComboId));
            l_ComboCommand.BeforeQueryStatus += l_SelectionCombo.BeforeQueryStatus;
            i_OleMenuCommandService.AddCommand(l_ComboCommand);

            var l_ListCommand = new OleMenuCommand(
                l_SelectionCombo.FillList, new CommandID(CommandDefinition.s_CommandSetGuid, (int)i_ListId));
            i_OleMenuCommandService.AddCommand(l_ListCommand);
        }

        private static FolderModeConfigurationSet Load(IWorkspace? i_IWorkspace)
        {
            return FolderModeConfigurationStore.Load(i_IWorkspace?.Location);
        }

        sealed class SelectionCombo
        {
            readonly Func<FolderModeConfigurationSet, IReadOnlyList<string>> m_entries;
            readonly Func<FolderModeConfigurationSet, string> m_active;
            readonly Func<FolderModeConfigurationSet, string, FolderModeConfigurationSet> m_select;

            public SelectionCombo(
                Func<FolderModeConfigurationSet, IReadOnlyList<string>> i_entries,
                Func<FolderModeConfigurationSet, string> i_active,
                Func<FolderModeConfigurationSet, string, FolderModeConfigurationSet> i_select)
            {
                m_entries = i_entries;
                m_active = i_active;
                m_select = i_select;
            }

            public void BeforeQueryStatus(object i_senderObject, EventArgs i_EventArgs)
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                if (i_senderObject is OleMenuCommand l_OleMenuCommand)
                {
                    bool l_isZigFolder = ZigWorkspaceContext.Mode == ZigWorkspaceMode.Folder;
                    l_OleMenuCommand.Visible = l_isZigFolder;
                    l_OleMenuCommand.Enabled = l_isZigFolder && !FolderModeBuildState.IsBuilding;
                }
            }

            public void FillList(object i_senderObject, EventArgs i_EventArgs)
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                if (i_EventArgs is OleMenuCmdEventArgs l_OleMenuCmdEventArgs && l_OleMenuCmdEventArgs.OutValue != IntPtr.Zero)
                {
                    string[] l_entries = m_entries(Load(FolderModeWorkspace.Current())).Concat(new[] { c_ConfigurationManagerEntry }).ToArray();
                    Marshal.GetNativeVariantForObject(l_entries, l_OleMenuCmdEventArgs.OutValue);
                }
            }

            public void Execute(object i_senderObject, EventArgs i_EventArgs)
            {
                ThreadHelper.ThrowIfNotOnUIThread();
                if (!(i_EventArgs is OleMenuCmdEventArgs l_OleMenuCmdEventArgs))
                {
                    return;
                }

                IWorkspace? l_IWorkspace = FolderModeWorkspace.Current();
                FolderModeConfigurationSet l_FolderModeConfigurationSet = Load(l_IWorkspace);

                if (l_OleMenuCmdEventArgs.OutValue != IntPtr.Zero)
                {
                    Marshal.GetNativeVariantForObject(m_active(l_FolderModeConfigurationSet), l_OleMenuCmdEventArgs.OutValue);
                    return;
                }

                if (!(l_OleMenuCmdEventArgs.InValue is string l_selectedString) || l_IWorkspace == null || FolderModeBuildState.IsBuilding)
                {
                    return;
                }

                if (l_selectedString == c_ConfigurationManagerEntry)
                {
                    ConfigurationManagerCommand.Show(l_IWorkspace);
                    return;
                }

                if (m_entries(l_FolderModeConfigurationSet).Contains(l_selectedString) && l_selectedString != m_active(l_FolderModeConfigurationSet))
                {
                    FolderModeConfigurationStore.Save(l_IWorkspace.Location, m_select(l_FolderModeConfigurationSet, l_selectedString));
                }
            }
        }
    }
}
