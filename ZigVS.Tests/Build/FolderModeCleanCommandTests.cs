namespace ZigVS.Tests.Build
{
    using System;
    using System.IO;
    using System.Threading.Tasks;
    using Microsoft.VisualStudio.TestTools.UnitTesting;
    using ZigVS.CoreCompatibility;
    using ZigVS.CoreCompatibility.Build;
    using ZigVS.Tests.Infrastructure;

    [TestClass]
    [TestCategory("Integration")]
    public sealed class FolderModeCleanCommandTests
    {
        static readonly FolderModeConfiguration Debug = FolderModeCommands.Debug;
        static readonly FolderModeConfiguration Fast = FolderModeCommands.Fast;

        static Task<ProcessRunResult> RunCleanAsync(TestProject project, string configuredStep) =>
            FolderModeCommands.RunAsync(project, FolderModeCleanCommand.Create(FolderModeCommands.Request(project, configuredStep)), "Clean");

        static string Describe(ProcessRunResult result) => FolderModeCommands.Describe(result);

        static void AssertDebugOutputAndSharedCacheDeleted(TestProject project, ProcessRunResult result)
        {
            Assert.AreEqual(0, result.ExitCode, "Clean failed." + Describe(result));
            Assert.IsFalse(Directory.Exists(project.OutputDirectory(Debug)), "zig-out of Debug is still there." + Describe(result));
            Assert.IsFalse(Directory.Exists(project.IntermediateDirectory), ".zig-cache is still there." + Describe(result));
            Assert.IsTrue(File.Exists(Path.Combine(project.OutputDirectory(Fast), "game.exe")), "Clean of Debug removed the output of fast.");
        }

        [DataTestMethod]
        [DataRow("uninstall")]
        [DataRow("")]
        public async Task ProjectWithoutCleanStep_OutputOfConfigurationAndSharedCacheAreDeletedAsync(string configuredStep)
        {
            using (TestProject project = FolderModeCommands.CreateBuiltProject(BuildZig.SingleExe("game")))
            {
                ProcessRunResult result = await RunCleanAsync(project, configuredStep);

                AssertDebugOutputAndSharedCacheDeleted(project, result);
            }
        }

        [TestMethod]
        public async Task CacheFoldersPerConfigurationFromOlderVersion_AreDeletedAsync()
        {
            using (TestProject project = FolderModeCommands.CreateBuiltProject(BuildZig.SingleExe("game")))
            {
                project.CreateEmptyFile(FolderModeCommands.CacheFileOfOlderVersion(project, Debug));
                project.CreateEmptyFile(FolderModeCommands.CacheFileOfOlderVersion(project, Fast));

                ProcessRunResult result = await RunCleanAsync(project, "");

                AssertDebugOutputAndSharedCacheDeleted(project, result);
            }
        }

        [DataTestMethod]
        [DataRow("uninstall")]
        [DataRow("")]
        public async Task ProjectWithCleanStep_ProjectCleanStepRunsAsync(string configuredStep)
        {
            using (TestProject project = FolderModeCommands.CreateBuiltProject(FolderModeCommands.BuildZigWithStep("clean")))
            {
                ProcessRunResult result = await RunCleanAsync(project, configuredStep);

                Assert.AreEqual(0, result.ExitCode, "Clean failed." + Describe(result));
                Assert.IsTrue(File.Exists(Path.Combine(project.Directory, "clean-ran.txt")), "The project's clean step did not run." + Describe(result));
            }
        }

        [TestMethod]
        public async Task ProjectCleanStepDeletesAllOfZigCache_SucceedsAsync()
        {
            using (TestProject project = FolderModeCommands.CreateBuiltProject(FolderModeCommands.BuildZigWithCleanStepDeletingZigCache))
            {
                ProcessRunResult result = await RunCleanAsync(project, "");

                Assert.AreEqual(0, result.ExitCode, "Clean failed." + Describe(result));
                Assert.IsFalse(Directory.Exists(project.IntermediateDirectory),
                    ".zig-cache is still there (the running build runner could not be deleted?)." + Describe(result));
            }
        }

        [TestMethod]
        public async Task CleanOptionNamesAStep_ThatStepRunsAsync()
        {
            using (TestProject project = FolderModeCommands.CreateBuiltProject(FolderModeCommands.BuildZigWithStep("wipe")))
            {
                ProcessRunResult result = await RunCleanAsync(project, "wipe");

                Assert.AreEqual(0, result.ExitCode, "Clean failed." + Describe(result));
                Assert.IsTrue(File.Exists(Path.Combine(project.Directory, "wipe-ran.txt")), "The configured step did not run." + Describe(result));
            }
        }

        [TestMethod]
        public async Task ProjectPathWithSpacesAndSpecialCharacters_OutputOfConfigurationAndSharedCacheAreDeletedAsync()
        {
            using (TestProject project = FolderModeCommands.CreateBuiltProject(BuildZig.SingleExe("game"), @"R&D (Clean) 100% done!\my game"))
            {
                ProcessRunResult result = await RunCleanAsync(project, "");

                AssertDebugOutputAndSharedCacheDeleted(project, result);
            }
        }

        [TestMethod]
        public async Task FileInUse_CleanFailsAndNamesTheFolderAsync()
        {
            using (TestProject project = FolderModeCommands.CreateBuiltProject(BuildZig.SingleExe("game")))
            using (new FileStream(Path.Combine(project.OutputDirectory(Debug), "game.exe"), FileMode.Open, FileAccess.Read, FileShare.None))
            {
                ProcessRunResult result = await RunCleanAsync(project, "");

                Assert.AreNotEqual(0, result.ExitCode, "Clean reported success although game.exe could not be deleted." + Describe(result));
                string text = result.StandardOutput + result.StandardError;
                TestAssert.Contains(text, "could not delete");
                TestAssert.Contains(text, project.OutputDirectory(Debug));
            }
        }

        [TestMethod]
        public async Task PathsLongerThanMaxPath_AreDeletedAsync()
        {
            using (TestProject project = FolderModeCommands.CreateBuiltProject(BuildZig.SingleExe("game")))
            {
                string deep = project.IntermediateDirectory;
                while (deep.Length < 300)
                {
                    deep = Path.Combine(deep, "0123456789abcdef0123456789abcdef");
                }

                try
                {
                    Directory.CreateDirectory(@"\\?\" + deep);
                    File.WriteAllText(@"\\?\" + Path.Combine(deep, "deep.obj"), "");
                }
                catch (Exception e) when (e is PathTooLongException || e is IOException || e is NotSupportedException || e is ArgumentException)
                {
                    Assert.Inconclusive("This test process cannot create paths longer than MAX_PATH: " + e.Message);
                }

                ProcessRunResult result = await RunCleanAsync(project, "");

                AssertDebugOutputAndSharedCacheDeleted(project, result);
            }
        }
    }
}
