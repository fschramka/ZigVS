namespace ZigVS.CoreCompatibility.Build
{
    using System.Linq;
    using System.Text;
    using ZigVS.CoreCompatibility.Processes;

    internal static class FolderModeBuildArguments
    {
        const char c_platformSplitter = '-';
        const char c_configurationSplitter = '|';

        internal const string VerboseArgument = "--verbose";

        internal static string Create(string configuration, string intermediateDirectory, string outputDirectory, string step = "", bool verbose = false)
        {
            var arguments = new StringBuilder("build ");
            string trimmedStep = (step ?? string.Empty).Trim();
            if (trimmedStep.Length > 0)
            {
                arguments.Append(trimmedStep).Append(' ');
            }

            if (verbose)
            {
                arguments.Append(VerboseArgument).Append(' ');
            }

            return arguments.Append(ConfigurationArguments(configuration, intermediateDirectory, outputDirectory)).ToString();
        }

        internal static string ConfigurationArguments(string configuration, string intermediateDirectory, string outputDirectory)
        {
            return string.Join(" ", ConfigurationArgumentList(configuration, intermediateDirectory, outputDirectory).Select(CommandLine.Quote));
        }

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

        internal static string ConvertConfigurationToDirectoryName(string? configuration)
        {
            return configuration == null
                ? ""
                : configuration.Replace(c_configurationSplitter, c_platformSplitter);
        }

        internal static string GetArchitecture(string configuration)
        {
            return configuration.Split(c_configurationSplitter)[0];
        }

        internal static string GetMode(string configuration)
        {
            return configuration.Split(c_configurationSplitter)[1];
        }
    }
}
