namespace ZigVS
{
    using Microsoft.VisualStudio.Workspace.Build;
    using ZigVS.CoreCompatibility.Build;

    internal sealed class ZigBuildContext : IBuildConfigurationContext
    {
        internal const string c_ConfigurationName = "Zig " + OutputNameCapturerCode.TargetZigVersion;

        public ZigBuildContext(string i_workspaceRoot, string i_workingDirectory, string i_buildFilePath)
        {
            WorkspaceRoot = i_workspaceRoot;
            WorkingDirectory = i_workingDirectory;
            BuildFilePath = i_buildFilePath;
        }

        public string BuildConfiguration => c_ConfigurationName;

        public string WorkspaceRoot { get; }

        public string WorkingDirectory { get; }

        public string BuildFilePath { get; }
    }
}
