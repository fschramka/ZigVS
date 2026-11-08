namespace ZigVS
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Microsoft.VisualStudio;
    using Microsoft.VisualStudio.Shell;
    using ZigVS.CoreCompatibility;
    using Task = System.Threading.Tasks.Task;

    internal static class BuildErrorList
    {
        static ErrorListProvider? s_ErrorListProvider;

        static ErrorListProvider GetErrorListProvider()
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (s_ErrorListProvider == null)
            {
                s_ErrorListProvider = new ErrorListProvider(ServiceProvider.GlobalProvider)
                {
                    ProviderName = Parameter.c_PackageNameString
                };
            }

            return s_ErrorListProvider;
        }

        public static Task ClearAsync(string i_buildFilePath)
        {
            return ReplaceAsync(i_buildFilePath, Array.Empty<ZigDiagnostic>());
        }

        public static async Task ReplaceAsync(string i_buildFilePath, IReadOnlyList<ZigDiagnostic> i_ZigDiagnostics)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            ErrorListProvider l_ErrorListProvider = GetErrorListProvider();

            l_ErrorListProvider.SuspendRefresh();
            try
            {
                BuildErrorTask[] l_previousTasks = l_ErrorListProvider.Tasks
                    .OfType<BuildErrorTask>()
                    .Where(t => string.Equals(t.BuildFilePath, i_buildFilePath, StringComparison.OrdinalIgnoreCase))
                    .ToArray();
                foreach (BuildErrorTask l_BuildErrorTask in l_previousTasks)
                {
                    l_ErrorListProvider.Tasks.Remove(l_BuildErrorTask);
                }

                foreach (ZigDiagnostic l_ZigDiagnostic in i_ZigDiagnostics)
                {
                    bool l_isWarning = l_ZigDiagnostic.Severity == ZigDiagnosticSeverity.Warning;
                    var l_BuildErrorTask = new BuildErrorTask(i_buildFilePath)
                    {
                        ErrorCategory = l_isWarning ? TaskErrorCategory.Warning : TaskErrorCategory.Error,
                        Priority = l_isWarning ? TaskPriority.Normal : TaskPriority.High,
                        Category = TaskCategory.BuildCompile,
                        Text = l_ZigDiagnostic.Message,
                        Document = l_ZigDiagnostic.File,
                        Line = Math.Max(0, l_ZigDiagnostic.Line - 1),
                        Column = Math.Max(0, l_ZigDiagnostic.Column - 1)
                    };
                    l_BuildErrorTask.Navigate += OnNavigate;
                    l_ErrorListProvider.Tasks.Add(l_BuildErrorTask);
                }
            }
            finally
            {
                l_ErrorListProvider.ResumeRefresh();
            }
        }

        static void OnNavigate(object i_sender, EventArgs i_EventArgs)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            if (i_sender is TaskListItem l_TaskListItem && !string.IsNullOrEmpty(l_TaskListItem.Document))
            {
                GetErrorListProvider().Navigate(l_TaskListItem, VSConstants.LOGVIEWID_Code);
            }
        }

        sealed class BuildErrorTask : ErrorTask
        {
            public BuildErrorTask(string i_buildFilePath)
            {
                BuildFilePath = i_buildFilePath;
            }

            public string BuildFilePath { get; }
        }
    }
}
