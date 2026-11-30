namespace ZigVS
{
    using Microsoft.VisualStudio.Shell;
    using System;
    using System.Runtime.InteropServices;
    using VsCommandBars = Microsoft.VisualStudio.CommandBars;

#nullable enable

    internal static class FolderModeToolbar
    {
        const string c_StandardToolbarName = "Standard";

        static readonly string[] s_DropdownCaptions = { "Zig Configuration", "Zig Platform" };

        internal static void ShowDropdowns(bool i_isVisible)
        {
            ThreadHelper.ThrowIfNotOnUIThread();
            try
            {
                if (!(Package.GetGlobalService(typeof(EnvDTE.DTE)) is EnvDTE.DTE l_DTE) ||
                    !(l_DTE.CommandBars is VsCommandBars._CommandBars l_CommandBars))
                {
                    return;
                }

                VsCommandBars.CommandBar l_StandardToolbar = l_CommandBars[c_StandardToolbarName];
                foreach (VsCommandBars.CommandBarControl l_Control in l_StandardToolbar.Controls)
                {
                    if (Array.IndexOf(s_DropdownCaptions, l_Control.Caption) >= 0 && l_Control.Visible != i_isVisible)
                    {
                        l_Control.Visible = i_isVisible;
                    }
                }
            }
            catch (Exception e) when (e is COMException || e is ArgumentException || e is InvalidCastException)
            {
            }
        }
    }
}
