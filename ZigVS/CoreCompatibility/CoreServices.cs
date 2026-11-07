namespace ZigVS.CoreCompatibility
{
    using ZigVS.Common;
    using ZigVS.CoreCompatibility.Build;
    using ZigVS.CoreCompatibility.Processes;
    using ZigVS.CoreCompatibility.Testing;
    using ZigVS.CoreCompatibility.Toolchain;

    internal static class CoreServices
    {
        static readonly IDiagnosticOutput s_Output = new OutputWindowDiagnosticOutput();
        static readonly IBuildArtifactResolver s_BuildArtifactResolver =
            new FolderModeBuildArtifactResolver(new OutputNameCapturer(new ProcessRunner(), s_Output), s_Output);
        static readonly ITestResultParser s_TestResultParser = new ZigTestResultParser();
        static readonly IZigToolchainProbe s_ToolchainProbe = new ZigToolchainProbe();

        internal static IBuildArtifactResolver BuildArtifactResolver
        {
            get { return s_BuildArtifactResolver; }
        }

        internal static ITestResultParser TestResultParser
        {
            get { return s_TestResultParser; }
        }

        internal static IZigToolchainProbe ToolchainProbe
        {
            get { return s_ToolchainProbe; }
        }
    }
}
