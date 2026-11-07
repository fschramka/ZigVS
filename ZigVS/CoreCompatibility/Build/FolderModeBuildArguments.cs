namespace ZigVS.CoreCompatibility.Build
{
    using System.Linq;
    using ZigVS.CoreCompatibility.Processes;

    /// <summary>
    /// Folder mode configurations ("x86_64-windows|Debug") and the "zig build" arguments derived from them.
    /// Build, Clean and the output name capturer use the same arguments, so they see the same build.
    /// </summary>
    internal static class FolderModeBuildArguments
    {
        const char c_platformSplitter = '-';
        const char c_configurationSplitter = '|';

        /// <summary>
        /// Arguments for "zig build &lt;step&gt;" as Build (Ctrl+Shift+B) runs it.
        /// <paramref name="step"/> is the option value as entered; it may contain further arguments.
        /// </summary>
        internal static string Create(string configuration, string intermediateDirectory, string outputDirectory, string step = "")
        {
            return "build " + step + " --verbose " + ConfigurationArguments(configuration, intermediateDirectory, outputDirectory);
        }

        /// <summary>
        /// -Dtarget/-Doptimize from the configuration and the per-configuration cache and exe directories,
        /// quoted for a command line.
        /// </summary>
        internal static string ConfigurationArguments(string configuration, string intermediateDirectory, string outputDirectory)
        {
            return string.Join(" ", ConfigurationArgumentList(configuration, intermediateDirectory, outputDirectory).Select(CommandLine.Quote));
        }

        /// <summary>The arguments of <see cref="ConfigurationArguments"/>, one per element, unquoted.</summary>
        internal static string[] ConfigurationArgumentList(string configuration, string intermediateDirectory, string outputDirectory)
        {
            return new[]
            {
                "-Dtarget=" + GetArchitecture(configuration),
                "-Doptimize=" + GetMode(configuration),
                "--cache-dir", intermediateDirectory,
                "--prefix-exe-dir", outputDirectory
            };
        }

        /// <summary>"x86_64-windows|Debug" → "x86_64-windows-Debug".</summary>
        internal static string ConvertConfigurationToDirectoryName(string? configuration)
        {
            return configuration == null
                ? ""
                : configuration.Replace(c_configurationSplitter, c_platformSplitter);
        }

        /// <summary>"x86_64-windows|Debug" → "x86_64-windows".</summary>
        internal static string GetArchitecture(string configuration)
        {
            return configuration.Split(c_configurationSplitter)[0];
        }

        /// <summary>"x86_64-windows|Debug" → "Debug".</summary>
        internal static string GetMode(string configuration)
        {
            return configuration.Split(c_configurationSplitter)[1];
        }
    }
}
