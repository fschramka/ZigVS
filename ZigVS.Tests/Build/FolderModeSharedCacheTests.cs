namespace ZigVS.Tests.Build
{
    using System.IO;
    using System.Linq;
    using System.Threading.Tasks;
    using Microsoft.VisualStudio.TestTools.UnitTesting;
    using ZigVS.CoreCompatibility;
    using ZigVS.CoreCompatibility.Build;
    using ZigVS.Tests.Infrastructure;

    [TestClass]
    [TestCategory("Integration")]
    public sealed class FolderModeSharedCacheTests
    {
        static readonly FolderModeConfiguration Debug = FolderModeCommands.Debug;
        static readonly FolderModeConfiguration Fast = FolderModeCommands.Fast;

        static async Task BuildAsync(TestProject project, string arguments, string what)
        {
            ProcessRunResult result = await FolderModeCommands.RunAsync(
                project, new ProcessCommand { FileName = Zig.ExePath, Arguments = arguments }, what);

            Assert.AreEqual(0, result.ExitCode, what + " failed." + FolderModeCommands.Describe(result));
        }

        static Task BuildLikeVisualStudioAsync(TestProject project, FolderModeConfiguration configuration) =>
            BuildAsync(
                project,
                FolderModeBuildArguments.Create(configuration, project.IntermediateDirectory, project.OutputDirectory(configuration)),
                "Build of " + configuration);

        static Task BuildOnCommandLineAsync(TestProject project, FolderModeConfiguration configuration) =>
            BuildAsync(
                project,
                $"build -Dtarget={configuration.Platform} -Doptimize={configuration.Optimize}",
                "zig build on the command line");

        static string[] DirectoryNames(string directory) =>
            Directory.Exists(directory)
                ? Directory.GetDirectories(directory).Select(Path.GetFileName).OrderBy(name => name, System.StringComparer.Ordinal).ToArray()
                : new string[0];

        static string[] CompiledObjects(TestProject project) =>
            DirectoryNames(Path.Combine(project.Directory, TestProject.IntermediateDirectoryName, "o"));

        [TestMethod]
        public async Task DebugAndFastBuilds_UseOneCacheFolderWithoutConfigurationFoldersAsync()
        {
            using (TestProject project = TestProject.Create())
            {
                project.WriteBuildZig(BuildZig.SingleExe("game"));
                string cache = Path.Combine(project.Directory, TestProject.IntermediateDirectoryName);

                await BuildLikeVisualStudioAsync(project, Debug);
                string[] afterDebug = CompiledObjects(project);
                await BuildLikeVisualStudioAsync(project, Fast);

                Assert.IsTrue(File.Exists(Path.Combine(project.OutputDirectory(Debug), "game.exe")), "game.exe of Debug was not built.");
                Assert.IsTrue(File.Exists(Path.Combine(project.OutputDirectory(Fast), "game.exe")), "game.exe of fast was not built.");
                Assert.IsTrue(afterDebug.Length > 0, "The Debug build wrote nothing into " + cache + @"\o.");
                Assert.IsTrue(CompiledObjects(project).Length > afterDebug.Length, "The fast build wrote nothing into " + cache + @"\o.");
                string[] cacheFolders = DirectoryNames(cache);
                CollectionAssert.DoesNotContain(cacheFolders, Debug.DirectoryName, "Folders in .zig-cache: " + string.Join(", ", cacheFolders));
                CollectionAssert.DoesNotContain(cacheFolders, Fast.DirectoryName, "Folders in .zig-cache: " + string.Join(", ", cacheFolders));
                CollectionAssert.AreEquivalent(
                    new[] { TestProject.IntermediateDirectoryName, "src", TestProject.OutputDirectoryName },
                    DirectoryNames(project.Directory),
                    "The builds created another folder in the project.");
            }
        }

        [DataTestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public async Task BuildInVisualStudioAndOnCommandLine_SecondBuildCompilesNothingAsync(bool visualStudioFirst)
        {
            using (TestProject project = TestProject.Create())
            {
                project.WriteBuildZig(BuildZig.SingleExe("game"));

                if (visualStudioFirst)
                {
                    await BuildLikeVisualStudioAsync(project, Debug);
                }
                else
                {
                    await BuildOnCommandLineAsync(project, Debug);
                }

                string[] afterFirstBuild = CompiledObjects(project);

                if (visualStudioFirst)
                {
                    await BuildOnCommandLineAsync(project, Debug);
                }
                else
                {
                    await BuildLikeVisualStudioAsync(project, Debug);
                }

                Assert.IsTrue(afterFirstBuild.Length > 0, @"The first build wrote nothing into .zig-cache\o.");
                CollectionAssert.AreEqual(
                    afterFirstBuild,
                    CompiledObjects(project),
                    @"The second build compiled again: .zig-cache\o has other entries than after the first build.");
            }
        }
    }
}
