namespace ZigVS.CoreCompatibility.Build
{
    using System;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using ZigVS.CoreCompatibility.Processes;

    /// <summary>
    /// Runs the output name capturer as a custom build runner:
    /// <c>zig build --build-file &lt;build.zig&gt; --build-runner &lt;capturer&gt; &lt;arguments of the real build&gt;</c>.
    /// zig compiles build.zig in place, with its imports and build.zig.zon dependencies, and runs the
    /// capturer instead of its standard build runner. The capturer runs build() and prints the installed
    /// executable as the last line of stdout.
    /// </summary>
    /// <remarks>
    /// Nothing is cached: zig caches the compiled runner itself, and a cache here would have to know every
    /// file build.zig depends on.
    /// </remarks>
    internal sealed class OutputNameCapturer : IOutputNameCapturer
    {
        /// <summary>File name of the capturer, written to the configuration's intermediate directory.</summary>
        internal const string RunnerFileName = "ZigVSBuildInfoRunner.zig";

        readonly IProcessRunner m_ProcessRunner;
        readonly IDiagnosticOutput m_Output;

        internal OutputNameCapturer(IProcessRunner processRunner, IDiagnosticOutput output)
        {
            m_ProcessRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
            m_Output = output ?? throw new ArgumentNullException(nameof(output));
        }

        public async Task<OutputNameCaptureResult> CaptureAsync(OutputNameCaptureRequest request, CancellationToken cancellationToken)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            if (!File.Exists(request.BuildFilePath))
            {
                return Fail($"Build file not found: '{request.BuildFilePath}'.");
            }

            if (string.IsNullOrWhiteSpace(request.ZigExePath) || !File.Exists(request.ZigExePath))
            {
                return Fail($"zig.exe not found: '{request.ZigExePath}'.");
            }

            try
            {
                Directory.CreateDirectory(request.IntermediateDirectory);
                string runnerPath = Path.Combine(request.IntermediateDirectory, RunnerFileName);
                File.WriteAllText(runnerPath, request.CapturerCode);

                string arguments =
                    "build" +
                    " --build-file " + CommandLine.Quote(request.BuildFilePath) +
                    " --build-runner " + CommandLine.Quote(runnerPath) +
                    " " + FolderModeBuildArguments.ConfigurationArguments(request.Configuration, request.IntermediateDirectory, request.OutputDirectory);

                ProcessRunResult run = await m_ProcessRunner.RunAsync(new ProcessRunRequest
                {
                    FileName = request.ZigExePath,
                    Arguments = arguments,
                    WorkingDirectory = Path.GetDirectoryName(request.BuildFilePath),
                    Timeout = request.Timeout
                }, cancellationToken).ConfigureAwait(false);

                if (run.TimedOut)
                {
                    return Fail($"zig build did not finish within {request.Timeout.TotalSeconds:0} s and was stopped (is it downloading a package?).", run.StandardError);
                }

                if (run.ExitCode != 0)
                {
                    return Fail($"zig build exited with code {run.ExitCode}.", run.StandardError);
                }

                string value = LastNonEmptyLine(run.StandardOutput);
                if (value.Length == 0)
                {
                    return Fail("The output name capturer printed nothing.", run.StandardError);
                }

                return new OutputNameCaptureResult
                {
                    Success = true,
                    Value = value,
                    StandardError = run.StandardError
                };
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception e)
            {
                return Fail(e.Message);
            }
        }

        /// <summary>build() may print to stdout itself; the capturer prints the path last.</summary>
        static string LastNonEmptyLine(string text)
        {
            return text
                .Split(new[] { "\r\n", "\n" }, StringSplitOptions.None)
                .Select(line => line.Trim())
                .LastOrDefault(line => line.Length != 0) ?? string.Empty;
        }

        OutputNameCaptureResult Fail(string message, string standardError = "")
        {
            m_Output.WriteLine("Error --- Could not get build output file name. --------------------------");
            m_Output.WriteLine(message);
            if (!string.IsNullOrWhiteSpace(standardError))
            {
                m_Output.WriteLine(standardError.TrimEnd());
            }

            m_Output.WriteLine(
                "The output name capturer is written for zig " + OutputNameCapturerCode.TargetZigVersion +
                ". With another zig version, update it under Tools > Options > ZigVS > Folder Mode > Output name capturer.");
            m_Output.WriteLine("--------------------------");

            return new OutputNameCaptureResult
            {
                Success = false,
                Message = message,
                StandardError = standardError
            };
        }
    }
}
