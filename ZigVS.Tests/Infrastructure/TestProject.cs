namespace ZigVS.Tests.Infrastructure
{
    using System;
    using System.IO;
    using System.Threading;
    using ZigVS.CoreCompatibility;
    using ZigVS.CoreCompatibility.Build;

    internal sealed class TestProject : IDisposable
    {
        internal static readonly FolderModeConfiguration Debug = new FolderModeConfiguration("x86_64-windows", "Debug");
        internal static readonly FolderModeConfiguration ReleaseFast = new FolderModeConfiguration("x86_64-windows", "ReleaseFast");
        internal static readonly FolderModeConfiguration LinuxDebug = new FolderModeConfiguration("x86_64-linux", "Debug");

        internal const string IntermediateDirectoryName = ".zig-cache";
        internal const string OutputDirectoryName = "zig-out";

        internal const string MainZig = "pub fn main() void {}\n";

        readonly string m_Root;

        TestProject(string root, string directory)
        {
            m_Root = root;
            Directory = directory;
        }

        internal string Directory { get; }

        internal string BuildFilePath => Path.Combine(Directory, Parameter.c_buildFileName);

        internal string FolderName => Path.GetFileName(Directory);

        internal static TestProject Create(string projectFolder = "project")
        {
            string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "TestProjects", Guid.NewGuid().ToString("N").Substring(0, 8));
            string directory = Path.Combine(root, projectFolder);
            System.IO.Directory.CreateDirectory(directory);
            var project = new TestProject(root, directory);
            project.WriteFile("src/main.zig", MainZig);
            return project;
        }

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

        internal string IntermediateDirectory(FolderModeConfiguration configuration) =>
            Path.Combine(Directory, IntermediateDirectoryName, configuration.DirectoryName);

        internal string OutputDirectory(FolderModeConfiguration configuration) =>
            Path.Combine(Directory, OutputDirectoryName, configuration.DirectoryName);

        internal string WriteFile(string relativePath, string content)
        {
            string path = Path.Combine(Directory, relativePath.Replace('/', Path.DirectorySeparatorChar));
            System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, content);
            return path;
        }

        internal string WriteBuildZig(string content) => WriteFile(Parameter.c_buildFileName, content);

        internal string CreateEmptyFile(string fullPath)
        {
            System.IO.Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
            File.WriteAllText(fullPath, "");
            return fullPath;
        }

        internal string CreateOutputFile(FolderModeConfiguration configuration, string fileName) =>
            CreateEmptyFile(Path.Combine(OutputDirectory(configuration), fileName));

        internal void CreateIntermediateDirectory(FolderModeConfiguration configuration) =>
            System.IO.Directory.CreateDirectory(IntermediateDirectory(configuration));

        internal BuildArtifactResolutionRequest ResolutionRequest(FolderModeConfiguration configuration, string zigExePath)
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

        internal OutputNameCaptureRequest CaptureRequest(FolderModeConfiguration configuration, string zigExePath)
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
