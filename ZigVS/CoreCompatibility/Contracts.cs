namespace ZigVS.CoreCompatibility
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>Finds the executable that a folder mode debug session has to start.</summary>
    internal interface IBuildArtifactResolver
    {
        Task<BuildArtifactResolutionResult> ResolveAsync(BuildArtifactResolutionRequest request, CancellationToken cancellationToken);
    }

    /// <summary>
    /// Runs the configure phase of build.zig (the "output name capturer") and returns what it printed:
    /// the installed executable.
    /// </summary>
    internal interface IOutputNameCapturer
    {
        Task<OutputNameCaptureResult> CaptureAsync(OutputNameCaptureRequest request, CancellationToken cancellationToken);
    }

    /// <summary>Starts an external process and collects its output.</summary>
    internal interface IProcessRunner
    {
        Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken);
    }

    /// <summary>Receives messages for the user (in VS: the General pane of the Output window).</summary>
    internal interface IDiagnosticOutput
    {
        void WriteLine(string message);
    }

    internal interface ITestResultParser
    {
        ZigTestParseResult Parse(ZigTestProcessOutput output);
    }

    internal interface IZigToolchainProbe
    {
        ToolchainProbeResult Probe(ToolchainProbeRequest request);
    }

    internal sealed class BuildArtifactResolutionRequest
    {
        public string BuildFilePath { get; set; } = string.Empty;
        public string IntermediateDirectory { get; set; } = string.Empty;
        public string OutputDirectory { get; set; } = string.Empty;
        public string WorkingDirectory { get; set; } = string.Empty;
        public string Configuration { get; set; } = string.Empty;
        public string FallbackExecutableBaseName { get; set; } = string.Empty;
        public string ExecutableExtension { get; set; } = string.Empty;
        public string ResolvedZigExePath { get; set; } = string.Empty;
        /// <summary>Zig source of the output name capturer, a complete build runner (Tools > Options > ZigVS > Folder Mode).</summary>
        public string CapturerCode { get; set; } = string.Empty;
    }

    internal sealed class OutputNameCaptureRequest
    {
        public string ZigExePath { get; set; } = string.Empty;
        public string BuildFilePath { get; set; } = string.Empty;
        /// <summary>Folder mode configuration, e.g. "x86_64-windows|Debug".</summary>
        public string Configuration { get; set; } = string.Empty;
        /// <summary>.zig-cache\&lt;configuration&gt; of the project.</summary>
        public string IntermediateDirectory { get; set; } = string.Empty;
        /// <summary>zig-out\&lt;configuration&gt; of the project.</summary>
        public string OutputDirectory { get; set; } = string.Empty;
        public string CapturerCode { get; set; } = string.Empty;
        public TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(2);
    }

    internal sealed class OutputNameCaptureResult
    {
        public bool Success { get; set; }
        /// <summary>What the capturer printed: the executable's file name or full path.</summary>
        public string Value { get; set; } = string.Empty;
        /// <summary>Why the capture failed (empty on success).</summary>
        public string Message { get; set; } = string.Empty;
        public string StandardError { get; set; } = string.Empty;
    }

    internal sealed class ProcessRunRequest
    {
        public string FileName { get; set; } = string.Empty;
        public string Arguments { get; set; } = string.Empty;
        public string WorkingDirectory { get; set; } = string.Empty;
        /// <summary>Maximum run time; null waits forever.</summary>
        public TimeSpan? Timeout { get; set; }
    }

    internal sealed class ProcessRunResult
    {
        public int ExitCode { get; set; }
        public string StandardOutput { get; set; } = string.Empty;
        public string StandardError { get; set; } = string.Empty;
        /// <summary>True when the process was killed because it exceeded <see cref="ProcessRunRequest.Timeout"/>.</summary>
        public bool TimedOut { get; set; }
    }

    /// <summary>A command line VS runs as a LaunchCommand.</summary>
    internal sealed class ProcessCommand
    {
        public string FileName { get; set; } = string.Empty;
        public string Arguments { get; set; } = string.Empty;
    }

    internal sealed class FolderModeCleanCommandRequest
    {
        public string ZigExePath { get; set; } = string.Empty;
        public string Configuration { get; set; } = string.Empty;
        public string IntermediateDirectory { get; set; } = string.Empty;
        public string OutputDirectory { get; set; } = string.Empty;
        /// <summary>Value of the option "Clean" (Tools > Options > ZigVS > Folder Mode).</summary>
        public string ConfiguredStep { get; set; } = string.Empty;
    }

    internal sealed class BuildArtifactResolutionResult
    {
        public bool Success { get; set; }
        public string ArtifactFileName { get; set; } = string.Empty;
        public string ArtifactPath { get; set; } = string.Empty;
        public ArtifactNameSource NameSource { get; set; } = ArtifactNameSource.Unknown;
        public IReadOnlyList<string> AttemptedPaths { get; set; } = new string[0];
        public string Message { get; set; } = string.Empty;
    }

    internal enum ArtifactNameSource
    {
        Unknown = 0,
        BuildInfoCapturer = 1,
        FolderNameFallback = 2
    }

    internal sealed class ToolchainProbeRequest
    {
        public string Label { get; set; } = string.Empty;
        public string RawValue { get; set; } = string.Empty;
        public string ExpandedValue { get; set; } = string.Empty;
        public string DefaultFileName { get; set; } = string.Empty;
        public string PrimaryVersionArguments { get; set; } = string.Empty;
        public string FallbackVersionArguments { get; set; } = string.Empty;
    }

    internal sealed class ToolchainProbeResult
    {
        public string Label { get; set; } = string.Empty;
        public string RawValue { get; set; } = string.Empty;
        public string ExpandedValue { get; set; } = string.Empty;
        public string? ResolvedPath { get; set; }
        public bool ResolvedFromPath { get; set; }
        public bool Exists { get; set; }
        public bool VersionProbeAttempted { get; set; }
        public string VersionOutput { get; set; } = string.Empty;
        public SemanticVersion? SemanticVersion { get; set; }
        public ProbeStatus PathStatus { get; set; } = ProbeStatus.Info;
        public string PathMessage { get; set; } = string.Empty;
        public ProbeStatus VersionStatus { get; set; } = ProbeStatus.Info;
        public string VersionMessage { get; set; } = string.Empty;
        public ProbeStatus Status { get; set; } = ProbeStatus.Info;
    }

    internal sealed class ToolExecutionResult
    {
        public bool Succeeded { get; set; }
        public string Output { get; set; } = string.Empty;
    }

    internal enum ProbeStatus
    {
        Ok = 0,
        Info = 1,
        Warning = 2,
        Error = 3
    }

    internal sealed class SemanticVersion
    {
        public string Raw { get; set; } = string.Empty;
        public int Major { get; set; }
        public int Minor { get; set; }
        public int Patch { get; set; }
    }

    internal sealed class ZigTestProcessOutput
    {
        public string StandardOutput { get; set; } = string.Empty;
        public string StandardError { get; set; } = string.Empty;
        public int ExitCode { get; set; }
    }

    internal sealed class ZigTestParseResult
    {
        public ZigTestOutcome Outcome { get; set; } = ZigTestOutcome.Failed;
        public string Output { get; set; } = string.Empty;
        public string? DiagnosticMessage { get; set; }
    }

    internal enum ZigTestOutcome
    {
        Passed = 0,
        Failed = 1,
        Skipped = 2,
        NotFound = 3
    }

    internal sealed class ProjectToolOverride
    {
        public string ProjectFilePath { get; set; } = string.Empty;
        public string RawValue { get; set; } = string.Empty;
        public string ExpandedValue { get; set; } = string.Empty;
    }
}
