namespace ZigVS.CoreCompatibility.Build
{
    using System;
    using System.IO;
    using System.Linq;

    internal static class ZigWorkspaceProbe
    {
        internal static bool HasBuildFile(string? workspaceRoot)
        {
            if (string.IsNullOrWhiteSpace(workspaceRoot))
            {
                return false;
            }

            try
            {
                return IsBuildFileIn(workspaceRoot!) || Directory.EnumerateDirectories(workspaceRoot!).Any(IsBuildFileIn);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)
            {
                return false;
            }
        }

        static bool IsBuildFileIn(string directory)
        {
            return File.Exists(Path.Combine(directory, Parameter.c_buildFileName));
        }
    }
}
