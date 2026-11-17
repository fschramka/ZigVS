namespace ZigVS.CoreCompatibility.Build
{
    using System;

    internal sealed class FolderModeConfiguration : IEquatable<FolderModeConfiguration>
    {
        internal static readonly FolderModeConfiguration Empty = new FolderModeConfiguration(string.Empty, string.Empty);

        internal FolderModeConfiguration(string platform, string optimize)
        {
            Platform = (platform ?? string.Empty).Trim();
            Optimize = (optimize ?? string.Empty).Trim();
        }

        internal string Platform { get; }

        internal string Optimize { get; }

        internal string DirectoryName => Platform.Length == 0 && Optimize.Length == 0 ? string.Empty : Platform + "-" + Optimize;

        public bool Equals(FolderModeConfiguration? other) =>
            other != null &&
            string.Equals(Platform, other.Platform, StringComparison.Ordinal) &&
            string.Equals(Optimize, other.Optimize, StringComparison.Ordinal);

        public override bool Equals(object? obj) => Equals(obj as FolderModeConfiguration);

        public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Platform) * 31 + StringComparer.Ordinal.GetHashCode(Optimize);

        public override string ToString() => Optimize + " " + Platform;
    }
}
