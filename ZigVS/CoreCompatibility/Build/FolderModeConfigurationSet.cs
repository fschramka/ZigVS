namespace ZigVS.CoreCompatibility.Build
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text;
    using System.Xml;

    internal sealed class FolderModeConfigurationSet
    {
        internal static readonly IReadOnlyList<string> OptimizeModes = new[] { "debug", "safe", "fast", "small" };

        static readonly Dictionary<string, string> s_FormerOptimizeModes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["ReleaseSafe"] = "safe",
            ["ReleaseFast"] = "fast",
            ["ReleaseSmall"] = "small"
        };

        const string c_RootElement = "ZigVSConfigurations";
        const string c_ConfigurationElement = "Configuration";
        const string c_PlatformElement = "Platform";
        const string c_ActivePlatformElement = "ActivePlatform";
        const string c_ActiveConfigurationElement = "ActiveConfiguration";

        static readonly char[] s_ListSeparators = { ' ', '\t', '\r', '\n', ';', ',' };
        static readonly char[] s_InvalidPlatformCharacters = { ' ', '\t', '\r', '\n', ';', ',', '|', '"' };

        internal static readonly FolderModeConfigurationSet Default = FromLists(
            "debug fast",
            "x86_64-windows aarch64-windows x86_64-linux aarch64-linux wasm32-wasi");

        internal FolderModeConfigurationSet(
            IEnumerable<string> configurations, IEnumerable<string> platforms, string? activeConfiguration, string? activePlatform)
        {
            Configurations = NormalizeConfigurations(configurations);
            Platforms = NormalizePlatforms(platforms);
            string? canonicalActiveConfiguration = CanonicalOptimizeMode(activeConfiguration);
            ActiveConfiguration = canonicalActiveConfiguration != null && Configurations.Contains(canonicalActiveConfiguration)
                ? canonicalActiveConfiguration
                : Configurations.FirstOrDefault() ?? string.Empty;
            string trimmedActivePlatform = (activePlatform ?? string.Empty).Trim();
            ActivePlatform = Platforms.Contains(trimmedActivePlatform) ? trimmedActivePlatform : Platforms.FirstOrDefault() ?? string.Empty;
        }

        internal IReadOnlyList<string> Configurations { get; }

        internal IReadOnlyList<string> Platforms { get; }

        internal string ActiveConfiguration { get; }

        internal string ActivePlatform { get; }

        internal FolderModeConfiguration Active => new FolderModeConfiguration(ActivePlatform, ActiveConfiguration);

        internal static string FilePath(string workspaceRoot) => Path.Combine(workspaceRoot, ".vs", "ZigVS", "Configurations.xml");

        internal static FolderModeConfigurationSet FromLists(string? configurationList, string? platformList) =>
            new FolderModeConfigurationSet(SplitList(configurationList), SplitList(platformList), null, null);

        internal static IReadOnlyList<string> SplitList(string? list) =>
            (list ?? string.Empty).Split(s_ListSeparators, StringSplitOptions.RemoveEmptyEntries);

        internal static bool IsValidPlatform(string? platform)
        {
            string trimmed = (platform ?? string.Empty).Trim();
            return trimmed.Length > 0 && trimmed.IndexOfAny(s_InvalidPlatformCharacters) < 0;
        }

        internal static string? CanonicalOptimizeMode(string? optimize)
        {
            string trimmed = (optimize ?? string.Empty).Trim();
            if (s_FormerOptimizeModes.TryGetValue(trimmed, out string renamed))
            {
                trimmed = renamed;
            }

            return OptimizeModes.FirstOrDefault(m => string.Equals(m, trimmed, StringComparison.OrdinalIgnoreCase));
        }

        internal FolderModeConfigurationSet WithActiveConfiguration(string? configuration) =>
            new FolderModeConfigurationSet(Configurations, Platforms, configuration, ActivePlatform);

        internal FolderModeConfigurationSet WithActivePlatform(string? platform) =>
            new FolderModeConfigurationSet(Configurations, Platforms, ActiveConfiguration, platform);

        internal static FolderModeConfigurationSet Load(string filePath, FolderModeConfigurationSet defaults)
        {
            if (!File.Exists(filePath))
            {
                return defaults;
            }

            try
            {
                var document = new XmlDocument();
                document.Load(filePath);
                XmlElement? root = document.DocumentElement;
                if (root == null || root.Name != c_RootElement)
                {
                    return defaults;
                }

                var loaded = new FolderModeConfigurationSet(
                    ChildValues(root, c_ConfigurationElement),
                    ChildValues(root, c_PlatformElement),
                    ChildValues(root, c_ActiveConfigurationElement).FirstOrDefault(),
                    ChildValues(root, c_ActivePlatformElement).FirstOrDefault());

                return new FolderModeConfigurationSet(
                    loaded.Configurations.Count > 0 ? loaded.Configurations : defaults.Configurations,
                    loaded.Platforms.Count > 0 ? loaded.Platforms : defaults.Platforms,
                    loaded.Configurations.Count > 0 ? loaded.ActiveConfiguration : defaults.ActiveConfiguration,
                    loaded.Platforms.Count > 0 ? loaded.ActivePlatform : defaults.ActivePlatform);
            }
            catch (XmlException)
            {
                return defaults;
            }
            catch (IOException)
            {
                return defaults;
            }
            catch (UnauthorizedAccessException)
            {
                return defaults;
            }
        }

        internal void Save(string filePath)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(filePath));

            var document = new XmlDocument();
            document.AppendChild(document.CreateXmlDeclaration("1.0", "utf-8", null));
            XmlElement root = document.CreateElement(c_RootElement);
            document.AppendChild(root);

            AppendChild(document, root, c_ActiveConfigurationElement, ActiveConfiguration);
            AppendChild(document, root, c_ActivePlatformElement, ActivePlatform);
            foreach (string configuration in Configurations)
            {
                AppendChild(document, root, c_ConfigurationElement, configuration);
            }

            foreach (string platform in Platforms)
            {
                AppendChild(document, root, c_PlatformElement, platform);
            }

            var settings = new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(false) };
            using (XmlWriter writer = XmlWriter.Create(filePath, settings))
            {
                document.Save(writer);
            }
        }

        static IEnumerable<string> ChildValues(XmlElement root, string name) =>
            root.ChildNodes.OfType<XmlElement>().Where(e => e.Name == name).Select(e => e.InnerText);

        static void AppendChild(XmlDocument document, XmlElement parent, string name, string value)
        {
            XmlElement element = document.CreateElement(name);
            element.InnerText = value;
            parent.AppendChild(element);
        }

        static IReadOnlyList<string> NormalizeConfigurations(IEnumerable<string>? configurations)
        {
            var selected = new HashSet<string>(
                (configurations ?? Enumerable.Empty<string>())
                    .Select(CanonicalOptimizeMode)
                    .Where(m => m != null)
                    .Select(m => m!),
                StringComparer.Ordinal);
            return OptimizeModes.Where(selected.Contains).ToArray();
        }

        static IReadOnlyList<string> NormalizePlatforms(IEnumerable<string>? platforms)
        {
            var result = new List<string>();
            foreach (string platform in platforms ?? Enumerable.Empty<string>())
            {
                string trimmed = (platform ?? string.Empty).Trim();
                if (IsValidPlatform(trimmed) && !result.Contains(trimmed, StringComparer.Ordinal))
                {
                    result.Add(trimmed);
                }
            }

            return result;
        }
    }
}
