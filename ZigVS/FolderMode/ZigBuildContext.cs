namespace ZigVS
{
    using Microsoft.VisualStudio.Workspace.Build;
    using ZigVS.CoreCompatibility;

    internal sealed class ZigBuildContext : IBuildConfigurationContext
    {
        public ZigBuildContext(string i_configuration, ProcessCommand i_Command, string i_workingDirectory, string i_buildFilePath)
        {
            BuildConfiguration = i_configuration;
            Command = i_Command;
            WorkingDirectory = i_workingDirectory;
            BuildFilePath = i_buildFilePath;
        }

        public string BuildConfiguration { get; }

        public ProcessCommand Command { get; }

        public string WorkingDirectory { get; }

        public string BuildFilePath { get; }
    }
}
