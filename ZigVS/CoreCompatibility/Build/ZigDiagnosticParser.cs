namespace ZigVS.CoreCompatibility.Build
{
    using System;
    using System.IO;
    using System.Text.RegularExpressions;

    internal static class ZigDiagnosticParser
    {
        static readonly Regex s_LocatedRegex = new Regex(
            @"^(?<file>.+?):(?<line>\d+):(?<column>\d+): (?<kind>error|warning): (?<message>.*)$",
            RegexOptions.Compiled);

        static readonly Regex s_UnlocatedRegex = new Regex(
            @"^(?<kind>error|warning): (?<message>.+)$",
            RegexOptions.Compiled);

        static readonly Regex s_BuildSummaryRegex = new Regex(
            @"^(the following build command failed with exit code \d+:|\d+ compilation errors?|process exited with error code \d+)$",
            RegexOptions.Compiled);

        static readonly Regex s_CommandDirectoryRegex = new Regex(
            @"^failed command: cd (?<directory>.+?) && ",
            RegexOptions.Compiled);

        internal static ZigDiagnostic? Parse(string line, string workingDirectory)
        {
            if (string.IsNullOrEmpty(line))
            {
                return null;
            }

            Match located = s_LocatedRegex.Match(line);
            if (located.Success)
            {
                string file = located.Groups["file"].Value;
                return new ZigDiagnostic
                {
                    Severity = Severity(located.Groups["kind"].Value),
                    File = FullPath(file, workingDirectory),
                    RelativeFile = IsRooted(file) ? string.Empty : file,
                    Line = int.Parse(located.Groups["line"].Value),
                    Column = int.Parse(located.Groups["column"].Value),
                    Message = located.Groups["message"].Value
                };
            }

            Match unlocated = s_UnlocatedRegex.Match(line);
            if (unlocated.Success && !s_BuildSummaryRegex.IsMatch(unlocated.Groups["message"].Value))
            {
                return new ZigDiagnostic
                {
                    Severity = Severity(unlocated.Groups["kind"].Value),
                    Message = unlocated.Groups["message"].Value
                };
            }

            return null;
        }

        internal static string? ParseCommandDirectory(string line)
        {
            Match match = s_CommandDirectoryRegex.Match(line ?? string.Empty);
            return match.Success ? match.Groups["directory"].Value : null;
        }

        static ZigDiagnosticSeverity Severity(string kind) =>
            kind == "warning" ? ZigDiagnosticSeverity.Warning : ZigDiagnosticSeverity.Error;

        static bool IsRooted(string file)
        {
            try
            {
                return Path.IsPathRooted(file);
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        internal static string FullPath(string file, string workingDirectory)
        {
            try
            {
                return Path.IsPathRooted(file) || string.IsNullOrEmpty(workingDirectory)
                    ? Path.GetFullPath(file)
                    : Path.GetFullPath(Path.Combine(workingDirectory, file));
            }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is PathTooLongException)
            {
                return file;
            }
        }
    }
}
