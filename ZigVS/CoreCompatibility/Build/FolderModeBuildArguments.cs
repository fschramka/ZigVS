namespace ZigVS.CoreCompatibility.Build
{
    using System.Linq;
    using System.Text;
    using ZigVS.CoreCompatibility.Processes;

    internal static class FolderModeBuildArguments
    {
        internal const string VerboseArgument = "--verbose";

        internal static string Create(FolderModeConfiguration configuration, string intermediateDirectory, string outputDirectory, string step = "", bool verbose = false)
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

        internal static string ConfigurationArguments(FolderModeConfiguration configuration, string intermediateDirectory, string outputDirectory)
        {
            return string.Join(" ", ConfigurationArgumentList(configuration, intermediateDirectory, outputDirectory).Select(CommandLine.Quote));
        }

        internal static string[] ConfigurationArgumentList(FolderModeConfiguration configuration, string intermediateDirectory, string outputDirectory)
        {
            return new[]
            {
                "-Dtarget=" + configuration.Platform,
                "-Doptimize=" + configuration.Optimize,
                "--cache-dir", intermediateDirectory,
                "--prefix-exe-dir", outputDirectory
            };
        }
    }
}
