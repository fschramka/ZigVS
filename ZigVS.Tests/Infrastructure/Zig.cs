namespace ZigVS.Tests.Infrastructure
{
    using System;
    using Microsoft.VisualStudio.TestTools.UnitTesting;
    using ZigVS.CoreCompatibility;
    using ZigVS.CoreCompatibility.Toolchain;

    /// <summary>
    /// The zig.exe the integration tests run. It is found the same way ZigVS finds it with its default
    /// setting (Tools > Options > ZigVS > Tool Path = "zig.exe"): through PATH.
    /// </summary>
    internal static class Zig
    {
        static readonly Lazy<ToolchainProbeResult> s_Probe = new Lazy<ToolchainProbeResult>(() =>
            new ZigToolchainProbe().Probe(new ToolchainProbeRequest
            {
                Label = "zig",
                RawValue = Parameter.c_compilerFileName,
                ExpandedValue = Parameter.c_compilerFileName,
                DefaultFileName = Parameter.c_compilerFileName,
                PrimaryVersionArguments = "version"
            }));

        /// <summary>Full path of zig.exe; marks the test inconclusive when zig is not on PATH.</summary>
        internal static string ExePath
        {
            get
            {
                string? path = s_Probe.Value.ResolvedPath;
                if (string.IsNullOrWhiteSpace(path))
                {
                    Assert.Inconclusive("zig.exe was not found on PATH. The integration tests need the zig toolchain ZigVS uses.");
                }

                return path!;
            }
        }

        /// <summary>Output of "zig version", e.g. "0.16.0".</summary>
        internal static string Version
        {
            get
            {
                _ = ExePath;
                return s_Probe.Value.VersionOutput.Trim();
            }
        }
    }
}
