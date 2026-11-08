namespace ZigVS.CoreCompatibility.Build
{
    using System;
    using System.Text;

    internal static class FolderModeRebuildCommand
    {
        internal static ProcessCommand Create(FolderModeCleanCommandRequest request)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            string clean = FolderModeCleanCommand.IsAutomatic(request.ConfiguredStep)
                ? "Invoke-ZigVSAutomaticClean"
                : "Invoke-ZigVSStep -Step " + FolderModeScript.StepArray(request.ConfiguredStep);

            var script = new StringBuilder(FolderModeScript.Prelude(request));
            script.AppendLine("$exitCode = " + clean);
            script.AppendLine("if ($exitCode -ne 0) { exit $exitCode }");
            script.AppendLine("[Console]::Out.WriteLine('Building.')");
            script.AppendLine("exit (Invoke-ZigVSStep -Step " + FolderModeScript.StepArray(request.BuildStep) + ")");
            return FolderModeScript.Command(script.ToString());
        }
    }
}
