namespace ZigVS.CoreCompatibility.Build
{
    using System;

    internal static class FolderModeCleanCommand
    {
        internal const string UninstallStep = "uninstall";

        internal static ProcessCommand Create(FolderModeCleanCommandRequest request)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            if (IsAutomatic(request.ConfiguredStep))
            {
                return FolderModeScript.Command(FolderModeScript.Prelude(request) + "exit (Invoke-ZigVSAutomaticClean)" + Environment.NewLine);
            }

            return new ProcessCommand
            {
                FileName = request.ZigExePath,
                Arguments = FolderModeBuildArguments.Create(request.Configuration, request.IntermediateDirectory, request.OutputDirectory, request.ConfiguredStep, request.Verbose)
            };
        }

        internal static bool IsAutomatic(string? configuredStep)
        {
            string step = (configuredStep ?? string.Empty).Trim();
            return step.Length == 0 || step.Equals(UninstallStep, StringComparison.OrdinalIgnoreCase);
        }
    }
}
