namespace ZigVS.CoreCompatibility.Build
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// Finds the executable to debug: asks the output name capturer, falls back to the project folder name
    /// when the capturer fails, and checks that the file exists.
    /// </summary>
    internal sealed class FolderModeBuildArtifactResolver : IBuildArtifactResolver
    {
        readonly IOutputNameCapturer m_Capturer;
        readonly IDiagnosticOutput m_Output;

        internal FolderModeBuildArtifactResolver(IOutputNameCapturer capturer, IDiagnosticOutput output)
        {
            m_Capturer = capturer ?? throw new ArgumentNullException(nameof(capturer));
            m_Output = output ?? throw new ArgumentNullException(nameof(output));
        }

        public async Task<BuildArtifactResolutionResult> ResolveAsync(BuildArtifactResolutionRequest request, CancellationToken cancellationToken)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            List<string> attemptedPaths = new List<string>();

            OutputNameCaptureResult capture = await m_Capturer.CaptureAsync(new OutputNameCaptureRequest
            {
                ZigExePath = request.ResolvedZigExePath,
                BuildFilePath = request.BuildFilePath,
                Configuration = request.Configuration,
                IntermediateDirectory = request.IntermediateDirectory,
                OutputDirectory = request.OutputDirectory,
                CapturerCode = request.CapturerCode
            }, cancellationToken).ConfigureAwait(false);

            string artifactName = capture.Success ? (capture.Value ?? string.Empty).Trim() : string.Empty;
            ArtifactNameSource nameSource = ArtifactNameSource.BuildInfoCapturer;

            if (artifactName.Length == 0)
            {
                artifactName = (request.FallbackExecutableBaseName ?? string.Empty).Trim();
                nameSource = ArtifactNameSource.FolderNameFallback;

                string reason = string.IsNullOrWhiteSpace(capture.Message) ? "It returned no name." : capture.Message;
                m_Output.WriteLine(artifactName.Length == 0
                    ? "Output name capturer failed. " + reason
                    : $"Output name capturer failed, using folder name '{artifactName}'. {reason}");
            }

            if (artifactName.Length == 0)
            {
                return new BuildArtifactResolutionResult
                {
                    Success = false,
                    NameSource = ArtifactNameSource.Unknown,
                    AttemptedPaths = attemptedPaths,
                    Message = "Could not determine the executable name."
                };
            }

            foreach (string candidatePath in GetCandidatePaths(request.OutputDirectory, request.WorkingDirectory, artifactName, request.ExecutableExtension))
            {
                attemptedPaths.Add(candidatePath);
                if (File.Exists(candidatePath))
                {
                    return new BuildArtifactResolutionResult
                    {
                        Success = true,
                        ArtifactFileName = Path.GetFileName(candidatePath),
                        ArtifactPath = candidatePath,
                        NameSource = nameSource,
                        AttemptedPaths = attemptedPaths,
                        Message = nameSource == ArtifactNameSource.BuildInfoCapturer
                            ? "Resolved using the output name capturer."
                            : "The output name capturer failed. Resolved using the folder name fallback."
                    };
                }
            }

            return new BuildArtifactResolutionResult
            {
                Success = false,
                ArtifactFileName = Path.GetFileName(artifactName),
                NameSource = nameSource,
                AttemptedPaths = attemptedPaths,
                Message = nameSource == ArtifactNameSource.BuildInfoCapturer
                    ? "The output name capturer returned an executable that does not exist. Was the project built?"
                    : "The output name capturer failed, and the folder name fallback was not found in the output directory."
            };
        }

        /// <summary>
        /// The capturer returns the installed path, normally absolute. A relative path is relative to the
        /// build root (the project folder); a plain file name (folder name fallback, a user-edited capturer)
        /// is looked up in the output directory. Each candidate is also tried with the executable extension.
        /// </summary>
        static IEnumerable<string> GetCandidatePaths(string outputDirectory, string workingDirectory, string artifactName, string executableExtension)
        {
            var candidates = new List<string>();
            foreach (string? basePath in GetBasePaths(outputDirectory, workingDirectory, artifactName))
            {
                if (basePath == null || candidates.Contains(basePath, StringComparer.OrdinalIgnoreCase))
                {
                    continue;
                }

                candidates.Add(basePath);
                if (!string.IsNullOrWhiteSpace(executableExtension) &&
                    !basePath.EndsWith(executableExtension, StringComparison.OrdinalIgnoreCase))
                {
                    candidates.Add(basePath + executableExtension);
                }
            }

            return candidates;
        }

        static string?[] GetBasePaths(string outputDirectory, string workingDirectory, string artifactName)
        {
            try
            {
                if (Path.IsPathRooted(artifactName))
                {
                    return new string?[] { artifactName };
                }

                return new[]
                {
                    string.IsNullOrWhiteSpace(outputDirectory) ? null : Path.Combine(outputDirectory, artifactName),
                    string.IsNullOrWhiteSpace(workingDirectory) ? null : Path.Combine(workingDirectory, artifactName)
                };
            }
            catch (ArgumentException)
            {
                // not a valid path (e.g. stray output of a user-edited capturer)
                return new string?[0];
            }
        }
    }
}
