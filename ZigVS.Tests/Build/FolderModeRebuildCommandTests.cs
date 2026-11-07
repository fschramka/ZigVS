namespace ZigVS.Tests.Build
{
    using System.IO;
    using System.Threading.Tasks;
    using Microsoft.VisualStudio.TestTools.UnitTesting;
    using ZigVS.CoreCompatibility;
    using ZigVS.CoreCompatibility.Build;
    using ZigVS.Tests.Infrastructure;

    [TestClass]
    [TestCategory("Integration")]
    public sealed class FolderModeRebuildCommandTests
    {
        const string Debug = FolderModeCommands.Debug;
        const string ReleaseFast = FolderModeCommands.ReleaseFast;

        static Task<ProcessRunResult> RunRebuildAsync(TestProject project, string configuredCleanStep, string buildStep = "") =>
            FolderModeCommands.RunAsync(project, FolderModeRebuildCommand.Create(FolderModeCommands.Request(project, configuredCleanStep, buildStep)), "Rebuild");

        static string Describe(ProcessRunResult result) => FolderModeCommands.Describe(result);

        static void AssertExeWasBuilt(TestProject project, ProcessRunResult result)
        {
            string exe = Path.Combine(project.OutputDirectory(Debug), "game.exe");
            Assert.IsTrue(File.Exists(exe) && new FileInfo(exe).Length > 0, "game.exe was not built." + Describe(result));
        }

        [DataTestMethod]
        [DataRow("uninstall")]
        [DataRow("")]
        public async Task ProjectWithoutCleanStep_StaleFilesAreDeletedAndExeIsBuiltAsync(string configuredCleanStep)
        {
            using (TestProject project = FolderModeCommands.CreateBuiltProject(BuildZig.SingleExe("game")))
            {
                ProcessRunResult result = await RunRebuildAsync(project, configuredCleanStep);

                Assert.AreEqual(0, result.ExitCode, "Rebuild failed." + Describe(result));
                Assert.IsFalse(File.Exists(FolderModeCommands.StaleCacheFile(project, Debug)), "Clean did not run: the old cache file is still there." + Describe(result));
                AssertExeWasBuilt(project, result);
                Assert.IsTrue(File.Exists(FolderModeCommands.StaleCacheFile(project, ReleaseFast)), "Rebuild of Debug touched the ReleaseFast cache.");
            }
        }

        [TestMethod]
        public async Task ProjectWithCleanStep_CleanStepRunsThenExeIsBuiltAsync()
        {
            using (TestProject project = FolderModeCommands.CreateBuiltProject(FolderModeCommands.BuildZigWithStep("clean")))
            {
                ProcessRunResult result = await RunRebuildAsync(project, "");

                Assert.AreEqual(0, result.ExitCode, "Rebuild failed." + Describe(result));
                Assert.IsTrue(File.Exists(Path.Combine(project.Directory, "clean-ran.txt")), "The project's clean step did not run." + Describe(result));
                AssertExeWasBuilt(project, result);
            }
        }

        [TestMethod]
        public async Task CleanOptionNamesAStep_ThatStepRunsThenExeIsBuiltAsync()
        {
            using (TestProject project = FolderModeCommands.CreateBuiltProject(FolderModeCommands.BuildZigWithStep("wipe")))
            {
                ProcessRunResult result = await RunRebuildAsync(project, "wipe");

                Assert.AreEqual(0, result.ExitCode, "Rebuild failed." + Describe(result));
                Assert.IsTrue(File.Exists(Path.Combine(project.Directory, "wipe-ran.txt")), "The configured clean step did not run." + Describe(result));
                AssertExeWasBuilt(project, result);
            }
        }

        [TestMethod]
        public async Task BuildOptionNamesAStep_ThatStepRunsAfterCleanAsync()
        {
            using (TestProject project = FolderModeCommands.CreateBuiltProject(FolderModeCommands.BuildZigWithStep("package")))
            {
                ProcessRunResult result = await RunRebuildAsync(project, "", buildStep: "package");

                Assert.AreEqual(0, result.ExitCode, "Rebuild failed." + Describe(result));
                Assert.IsFalse(File.Exists(FolderModeCommands.StaleCacheFile(project, Debug)), "Clean did not run." + Describe(result));
                Assert.IsTrue(File.Exists(Path.Combine(project.Directory, "package-ran.txt")), "The configured build step did not run." + Describe(result));
            }
        }

        [TestMethod]
        public async Task CleanFails_BuildDoesNotRunAsync()
        {
            using (TestProject project = FolderModeCommands.CreateBuiltProject(BuildZig.SingleExe("game")))
            using (new FileStream(Path.Combine(project.OutputDirectory(Debug), "game.exe"), FileMode.Open, FileAccess.Read, FileShare.None))
            {
                ProcessRunResult result = await RunRebuildAsync(project, "");

                Assert.AreNotEqual(0, result.ExitCode, "Rebuild reported success although Clean failed." + Describe(result));
                TestAssert.Contains(result.StandardOutput + result.StandardError, "could not delete");
                TestAssert.DoesNotContain(result.StandardOutput, "Building.", "The build started although Clean failed.");
            }
        }
    }
}
