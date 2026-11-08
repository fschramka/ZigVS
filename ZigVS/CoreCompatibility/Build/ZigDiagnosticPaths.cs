namespace ZigVS.CoreCompatibility.Build
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    internal static class ZigDiagnosticPaths
    {
        internal static IReadOnlyList<ZigDiagnostic> Resolve(
            IReadOnlyList<ZigDiagnostic> diagnostics,
            string workingDirectory,
            IReadOnlyList<string> commandDirectories,
            Func<string, bool> fileExists)
        {
            string[] baseDirectories = commandDirectories
                .Select(d => ZigDiagnosticParser.FullPath(d, workingDirectory))
                .Concat(new[] { workingDirectory })
                .Where(d => !string.IsNullOrEmpty(d))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            return diagnostics.Select(d => d.RelativeFile.Length == 0 ? d : Resolve(d, baseDirectories, fileExists)).ToArray();
        }

        static ZigDiagnostic Resolve(ZigDiagnostic diagnostic, string[] baseDirectories, Func<string, bool> fileExists)
        {
            foreach (string baseDirectory in baseDirectories)
            {
                string candidate = ZigDiagnosticParser.FullPath(diagnostic.RelativeFile, baseDirectory);
                if (fileExists(candidate))
                {
                    return new ZigDiagnostic
                    {
                        Severity = diagnostic.Severity,
                        File = candidate,
                        RelativeFile = diagnostic.RelativeFile,
                        Line = diagnostic.Line,
                        Column = diagnostic.Column,
                        Message = diagnostic.Message
                    };
                }
            }

            return diagnostic;
        }
    }
}
