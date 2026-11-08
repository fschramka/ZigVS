namespace ZigVS
{
    using System;
    using System.Collections.Generic;
    using Microsoft.VisualStudio;
    using Microsoft.VisualStudio.Shell;
    using Microsoft.VisualStudio.Shell.Interop;
    using Microsoft.VisualStudio.TextManager.Interop;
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

        public static async Task ClearAsync()
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            GetErrorListProvider().Tasks.Clear();
        }

        public static async Task AddAsync(IReadOnlyList<ZigDiagnostic> i_ZigDiagnostics)
        {
            await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
            ErrorListProvider l_ErrorListProvider = GetErrorListProvider();

            l_ErrorListProvider.SuspendRefresh();
            try
            {
                foreach (ZigDiagnostic l_ZigDiagnostic in i_ZigDiagnostics)
                {
                    bool l_isWarning = l_ZigDiagnostic.Severity == ZigDiagnosticSeverity.Warning;
                    var l_ErrorTask = new ErrorTask
                    {
                        ErrorCategory = l_isWarning ? TaskErrorCategory.Warning : TaskErrorCategory.Error,
                        Priority = l_isWarning ? TaskPriority.Normal : TaskPriority.High,
                        Category = TaskCategory.BuildCompile,
                        Text = l_ZigDiagnostic.Message,
                        Document = l_ZigDiagnostic.File,
                        Line = Math.Max(0, l_ZigDiagnostic.Line - 1),
                        Column = Math.Max(0, l_ZigDiagnostic.Column - 1)
                    };
                    l_ErrorTask.Navigate += OnNavigate;
                    l_ErrorListProvider.Tasks.Add(l_ErrorTask);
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
            if (!(i_sender is TaskListItem l_TaskListItem) || string.IsNullOrEmpty(l_TaskListItem.Document))
            {
                return;
            }

            if (!(ServiceProvider.GlobalProvider.GetService(typeof(SVsUIShellOpenDocument)) is IVsUIShellOpenDocument l_IVsUIShellOpenDocument))
            {
                return;
            }

            Guid l_logicalViewGuid = VSConstants.LOGVIEWID_Code;
            if (ErrorHandler.Failed(l_IVsUIShellOpenDocument.OpenDocumentViaProject(
                    l_TaskListItem.Document, ref l_logicalViewGuid, out _, out _, out _, out IVsWindowFrame l_IVsWindowFrame)) ||
                l_IVsWindowFrame == null)
            {
                return;
            }

            if (ErrorHandler.Failed(l_IVsWindowFrame.GetProperty((int)__VSFPROPID.VSFPROPID_DocData, out object l_docData)))
            {
                return;
            }

            IVsTextBuffer? l_IVsTextBuffer = l_docData as IVsTextBuffer;
            if (l_IVsTextBuffer == null &&
                l_docData is IVsTextBufferProvider l_IVsTextBufferProvider &&
                ErrorHandler.Succeeded(l_IVsTextBufferProvider.GetTextBuffer(out IVsTextLines l_IVsTextLines)))
            {
                l_IVsTextBuffer = l_IVsTextLines;
            }

            if (l_IVsTextBuffer == null ||
                !(ServiceProvider.GlobalProvider.GetService(typeof(SVsTextManager)) is IVsTextManager l_IVsTextManager))
            {
                return;
            }

            l_IVsTextManager.NavigateToLineAndColumn(
                l_IVsTextBuffer, ref l_logicalViewGuid,
                l_TaskListItem.Line, l_TaskListItem.Column, l_TaskListItem.Line, l_TaskListItem.Column);
        }
    }
}
