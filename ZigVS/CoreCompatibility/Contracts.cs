namespace ZigVS.CoreCompatibility
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using ZigVS.CoreCompatibility.Build;

    internal interface IBuildArtifactResolver
    {
        Task<BuildArtifactResolutionResult> ResolveAsync(BuildArtifactResolutionRequest request, CancellationToken cancellationToken);
    }

    internal interface IOutputNameCapturer
    {
        Task<OutputNameCaptureResult> CaptureAsync(OutputNameCaptureRequest request, CancellationToken cancellationToken);
    }

    internal interface IProcessRunner
    {
        Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken);
    }

    internal interface IDiagnosticOutput
    {
        void WriteLine(string message);
    }

    internal interface IBuildProgress
    {
        Task ReportAsync(int percent);

        Task CompleteAsync();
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
        public FolderModeConfiguration Configuration { get; set; } = FolderModeConfiguration.Empty;
        public string FallbackExecutableBaseName { get; set; } = string.Empty;
        public string ExecutableExtension { get; set; } = string.Empty;
        public string ResolvedZigExePath { get; set; } = string.Empty;
        public string CapturerCode { get; set; } = string.Empty;
        public string DebugArtifactName { get; set; } = string.Empty;
    }

    internal sealed class OutputNameCaptureRequest
    {
        public string ZigExePath { get; set; } = string.Empty;
        public string BuildFilePath { get; set; } = string.Empty;
        public FolderModeConfiguration Configuration { get; set; } = FolderModeConfiguration.Empty;
        public string IntermediateDirectory { get; set; } = string.Empty;
        public string OutputDirectory { get; set; } = string.Empty;
        public string CapturerCode { get; set; } = string.Empty;
        public string DebugArtifactName { get; set; } = string.Empty;
        public TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(2);
    }

    internal sealed class OutputNameCaptureResult
    {
        public bool Success { get; set; }
        public string Value { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public string StandardError { get; set; } = string.Empty;
    }

    internal sealed class ProcessRunRequest
    {
        public string FileName { get; set; } = string.Empty;
        public string Arguments { get; set; } = string.Empty;
        public string WorkingDirectory { get; set; } = string.Empty;
        public TimeSpan? Timeout { get; set; }
        public IDictionary<string, string> Environment { get; set; } = new Dictionary<string, string>();
        public Action<string>? OutputLine { get; set; }
    }

    internal sealed class ProcessRunResult
    {
        public int ExitCode { get; set; }
        public string StandardOutput { get; set; } = string.Empty;
        public string StandardError { get; set; } = string.Empty;
        public bool TimedOut { get; set; }
    }

    internal sealed class ProcessCommand
    {
        public string FileName { get; set; } = string.Empty;
        public string Arguments { get; set; } = string.Empty;
    }

    internal enum FolderModeOperation
    {
        Build,
        Rebuild,
        Clean
    }

    internal sealed class FolderModeBuildRequest
    {
        public FolderModeOperation Operation { get; set; } = FolderModeOperation.Build;
        public ProcessCommand Command { get; set; } = new ProcessCommand();
        public string WorkingDirectory { get; set; } = string.Empty;
        public string BuildFilePath { get; set; } = string.Empty;
        public FolderModeConfiguration Configuration { get; set; } = FolderModeConfiguration.Empty;
        public TimeSpan ProgressInterval { get; set; } = TimeSpan.FromMilliseconds(500);
    }

    internal sealed class FolderModeBuildResult
    {
        public bool Success { get; set; }
        public bool Canceled { get; set; }
        public int ExitCode { get; set; }
        public IReadOnlyList<ZigDiagnostic> Diagnostics { get; set; } = new ZigDiagnostic[0];
    }

    internal enum ZigDiagnosticSeverity
    {
        Error,
        Warning
    }

    internal sealed class ZigDiagnostic
    {
        public ZigDiagnosticSeverity Severity { get; set; }
        public string File { get; set; } = string.Empty;
        public string RelativeFile { get; set; } = string.Empty;
        public int Line { get; set; }
        public int Column { get; set; }
        public string Message { get; set; } = string.Empty;
    }

    internal sealed class FolderModeCleanCommandRequest
    {
        public string ZigExePath { get; set; } = string.Empty;
        public FolderModeConfiguration Configuration { get; set; } = FolderModeConfiguration.Empty;
        public string IntermediateDirectory { get; set; } = string.Empty;
        public string OutputDirectory { get; set; } = string.Empty;
        public string ConfiguredStep { get; set; } = string.Empty;
        public string BuildStep { get; set; } = string.Empty;
        public bool Verbose { get; set; }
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
