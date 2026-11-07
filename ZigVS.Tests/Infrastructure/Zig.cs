namespace ZigVS.Tests.Infrastructure
{
    using System;
    using Microsoft.VisualStudio.TestTools.UnitTesting;
    using ZigVS.CoreCompatibility;
    using ZigVS.CoreCompatibility.Toolchain;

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
