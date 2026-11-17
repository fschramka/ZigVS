namespace ZigVS
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using ZigVS.CoreCompatibility.Build;

    internal static class FolderModeConfigurationStore
    {
        static readonly object s_Lock = new object();
        static readonly Dictionary<string, CacheEntry> s_Cache = new Dictionary<string, CacheEntry>(StringComparer.OrdinalIgnoreCase);

        internal static FolderModeConfigurationSet Load(string? workspaceRoot)
        {
            if (string.IsNullOrEmpty(workspaceRoot))
            {
                return FolderModeConfigurationSet.Default;
            }

            string l_filePath = FolderModeConfigurationSet.FilePath(workspaceRoot!);
            lock (s_Lock)
            {
                DateTime l_lastWriteTimeUtc = File.Exists(l_filePath) ? File.GetLastWriteTimeUtc(l_filePath) : DateTime.MinValue;
                if (s_Cache.TryGetValue(l_filePath, out CacheEntry l_CacheEntry) && l_CacheEntry.LastWriteTimeUtc == l_lastWriteTimeUtc)
                {
                    return l_CacheEntry.Set;
                }

                FolderModeConfigurationSet l_Loaded = FolderModeConfigurationSet.Load(l_filePath, FolderModeConfigurationSet.Default);
                s_Cache[l_filePath] = new CacheEntry(l_lastWriteTimeUtc, l_Loaded);
                return l_Loaded;
            }
        }

        internal static void Save(string workspaceRoot, FolderModeConfigurationSet i_FolderModeConfigurationSet)
        {
            string l_filePath = FolderModeConfigurationSet.FilePath(workspaceRoot);
            lock (s_Lock)
            {
                i_FolderModeConfigurationSet.Save(l_filePath);
                s_Cache.Remove(l_filePath);
            }
        }

        sealed class CacheEntry
        {
            public CacheEntry(DateTime i_lastWriteTimeUtc, FolderModeConfigurationSet i_Set)
            {
                LastWriteTimeUtc = i_lastWriteTimeUtc;
                Set = i_Set;
            }

            public DateTime LastWriteTimeUtc { get; }

            public FolderModeConfigurationSet Set { get; }
        }
    }
}
