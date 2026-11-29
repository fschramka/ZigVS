namespace ZigVS.CoreCompatibility.Build
{
    using System;
    using System.IO;

    internal static class FolderModeDirectories
    {
        internal const string DefaultIntermediateDirectoryName = ".zig-cache";

        internal static string Intermediate(string workingDirectory, string? directoryName)
        {
            string name = (directoryName ?? string.Empty).Trim();
            if (name.Length != 0)
            {
                string path = Path.Combine(workingDirectory, name);
                if (!ContainsOrEquals(path, workingDirectory))
                {
                    return path;
                }
            }

            return Path.Combine(workingDirectory, DefaultIntermediateDirectoryName);
        }

        static bool ContainsOrEquals(string directory, string other)
        {
            return WithTrailingSeparator(other).StartsWith(WithTrailingSeparator(directory), StringComparison.OrdinalIgnoreCase);
        }

        static string WithTrailingSeparator(string directory)
        {
            return Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        }
    }
}
