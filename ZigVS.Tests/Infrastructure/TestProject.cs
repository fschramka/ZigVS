namespace ZigVS.Tests.Infrastructure
{
    using System;
    using System.IO;
    using System.Threading;
    using ZigVS.CoreCompatibility;
    using ZigVS.CoreCompatibility.Build;

    /// <summary>
    /// A temporary folder mode project: a folder with build.zig (and whatever else a test writes), laid out
    /// the way ZigVS builds it: .zig-cache\&lt;configuration&gt; and zig-out\&lt;configuration&gt;.
    /// </summary>
    /// <remarks>
    /// Projects live below the test output folder (not %TEMP%, which can contain 8.3 short names that
    /// zig and .NET would spell differently).
    /// </remarks>
    internal sealed class TestProject : IDisposable
    {
        internal const string Debug = "x86_64-windows|Debug";
        internal const string ReleaseFast = "x86_64-windows|ReleaseFast";
        internal const string LinuxDebug = "x86_64-linux|Debug";

        /// <summary>Default of the option "Intermediate Directory Name".</summary>
        internal const string IntermediateDirectoryName = ".zig-cache";
        /// <summary>Default of the option "Output Directory Name".</summary>
        internal const string OutputDirectoryName = "zig-out";

        internal const string MainZig = "pub fn main() void {}\n";

        readonly string m_Root;

        TestProject(string root, string directory)
        {
            m_Root = root;
            Directory = directory;
        }

        /// <summary>The folder that contains build.zig.</summary>
        internal string Directory { get; }

        internal string BuildFilePath => Path.Combine(Directory, Parameter.c_buildFileName);

        /// <summary>Name of the project folder; ZigVS's fallback exe name.</summary>
        internal string FolderName => Path.GetFileName(Directory);

        /// <param name="projectFolder">Relative path of the project folder (may contain spaces and subfolders).</param>
        internal static TestProject Create(string projectFolder = "project")
        {
            string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TestProjects", Guid.NewGuid().ToString("N").Substring(0, 8));
            string directory = Path.Combine(root, projectFolder);
            System.IO.Directory.CreateDirectory(directory);
            var project = new TestProject(root, directory);
            project.WriteFile("src/main.zig", MainZig);
            return project;
        }

        /// <summary>A copy of ZigVS.Tests\ZigProjects\&lt;<paramref name="template"/>&gt; (copied to the test output folder).</summary>
        internal static TestProject CreateFromTemplate(string template, string projectFolder = "project")
        {
            string source = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ZigProjects", template);
            if (!System.IO.Directory.Exists(source))
            {
                throw new DirectoryNotFoundException("Template project not found: " + source);
            }

            TestProject project = Create(projectFolder);
            foreach (string file in System.IO.Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                string target = Path.Combine(project.Directory, file.Substring(source.Length + 1));
                System.IO.Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(file, target, overwrite: true);
            }

            return project;
        }

        internal string IntermediateDirectory(string configuration) =>
            Path.Combine(Directory, IntermediateDirectoryName, FolderModeBuildArguments.ConvertConfigurationToDirectoryName(configuration));

        internal string OutputDirectory(string configuration) =>
            Path.Combine(Directory, OutputDirectoryName, FolderModeBuildArguments.ConvertConfigurationToDirectoryName(configuration));

        /// <summary>Writes a file below the project folder; '/' in <paramref name="relativePath"/> is allowed.</summary>
        internal string WriteFile(string relativePath, string content)
        {
            string path = Path.Combine(Directory, relativePath.Replace('/', Path.DirectorySeparatorChar));
            System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, content);
            return path;
        }

        internal string WriteBuildZig(string content) => WriteFile(Parameter.c_buildFileName, content);

        /// <summary>Creates an empty file, as if a build had produced it.</summary>
        internal string CreateEmptyFile(string fullPath)
        {
            System.IO.Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
            File.WriteAllText(fullPath, "");
            return fullPath;
        }

        /// <summary>Creates zig-out\&lt;configuration&gt;\&lt;fileName&gt;, as if the build had installed it.</summary>
        internal string CreateOutputFile(string configuration, string fileName) =>
            CreateEmptyFile(Path.Combine(OutputDirectory(configuration), fileName));

        /// <summary>Creates .zig-cache\&lt;configuration&gt;, as if the configuration had been built before.</summary>
        internal void CreateIntermediateDirectory(string configuration) =>
            System.IO.Directory.CreateDirectory(IntermediateDirectory(configuration));

        /// <summary>The request LaunchDebugTargetProvider sends when F5 is pressed for this project.</summary>
        internal BuildArtifactResolutionRequest ResolutionRequest(string configuration, string zigExePath)
        {
            return new BuildArtifactResolutionRequest
            {
                BuildFilePath = BuildFilePath,
                IntermediateDirectory = IntermediateDirectory(configuration),
                OutputDirectory = OutputDirectory(configuration),
                WorkingDirectory = Directory,
                Configuration = configuration,
                FallbackExecutableBaseName = FolderName,
                ExecutableExtension = Parameter.c_windowsExecutableFileExtension,
                ResolvedZigExePath = zigExePath,
                CapturerCode = OutputNameCapturerCode.Default
            };
        }

        /// <summary>The request the resolver sends to the output name capturer for this project.</summary>
        internal OutputNameCaptureRequest CaptureRequest(string configuration, string zigExePath)
        {
            return new OutputNameCaptureRequest
            {
                ZigExePath = zigExePath,
                BuildFilePath = BuildFilePath,
                Configuration = configuration,
                IntermediateDirectory = IntermediateDirectory(configuration),
                OutputDirectory = OutputDirectory(configuration),
                CapturerCode = OutputNameCapturerCode.Default
            };
        }

        public void Dispose()
        {
            // Best effort: a process started by a test may still hold a file for a moment.
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    if (System.IO.Directory.Exists(m_Root))
                    {
                        System.IO.Directory.Delete(m_Root, recursive: true);
                    }

                    return;
                }
                catch (IOException)
                {
                    Thread.Sleep(200);
                }
                catch (UnauthorizedAccessException)
                {
                    Thread.Sleep(200);
                }
            }
        }
    }
}
