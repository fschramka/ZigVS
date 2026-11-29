namespace ZigVS.CoreCompatibility.Build
{
    using System;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using ZigVS.CoreCompatibility.Processes;

    internal sealed class OutputNameCapturer : IOutputNameCapturer
    {
        internal const string RunnerFileName = "ZigVSBuildInfoRunner.zig";

        internal const string DebugArtifactVariable = "ZIGVS_DEBUG_ARTIFACT";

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

                var processRequest = new ProcessRunRequest
                {
                    FileName = request.ZigExePath,
                    Arguments =
                        "run " + CommandLine.Quote(runnerPath) +
                        " --cache-dir " + CommandLine.Quote(request.IntermediateDirectory) +
                        " -- " + CommandLine.Quote(request.ZigExePath) +
                        " --build-file " + CommandLine.Quote(request.BuildFilePath) +
                        " " + FolderModeBuildArguments.ConfigurationArguments(request.Configuration, request.IntermediateDirectory, request.OutputDirectory),
                    WorkingDirectory = Path.GetDirectoryName(request.BuildFilePath),
                    Timeout = request.Timeout
                };
                if (!string.IsNullOrWhiteSpace(request.DebugArtifactName))
                {
                    processRequest.Environment[DebugArtifactVariable] = request.DebugArtifactName.Trim();
                }

                ProcessRunResult run = await m_ProcessRunner.RunAsync(processRequest, cancellationToken).ConfigureAwait(false);

                if (run.TimedOut)
                {
                    return Fail($"The output name capturer did not finish within {request.Timeout.TotalSeconds:0} s and was stopped (is zig downloading a package?).", run.StandardError);
                }

                if (run.ExitCode != 0)
                {
                    return Fail($"The output name capturer exited with code {run.ExitCode}.", run.StandardError);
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
