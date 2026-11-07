namespace ZigVS.Tests.Build
{
    using System;
    using System.IO;
    using System.Threading;
    using Microsoft.VisualStudio.TestTools.UnitTesting;
    using ZigVS.CoreCompatibility;
    using ZigVS.CoreCompatibility.Build;
    using ZigVS.CoreCompatibility.Processes;
    using ZigVS.Tests.Infrastructure;

    /// <summary>
    /// Build > Clean in folder mode: runs the command ZigVS hands to VS, with zig.exe from PATH,
    /// in the project folder, and checks what is left afterwards.
    /// </summary>
    [TestClass]
    [TestCategory("Integration")]
    public sealed class FolderModeCleanCommandTests
    {
        const string Debug = TestProject.Debug;
        const string ReleaseFast = TestProject.ReleaseFast;

        /// <summary>build.zig with an exe and a step <paramref name="stepName"/> that writes "&lt;stepName&gt;-ran.txt" into the project folder.</summary>
        static string BuildZigWithStep(string stepName) => $$"""
            const std = @import("std");

            pub fn build(b: *std.Build) void {
                const target = b.standardTargetOptions(.{});
                const optimize = b.standardOptimizeOption(.{});
                const exe = b.addExecutable(.{
                    .name = "game",
                    .root_module = b.createModule(.{
                        .root_source_file = b.path("src/main.zig"),
                        .target = target,
                        .optimize = optimize,
                    }),
                });
                b.installArtifact(exe);

                const marker = b.addUpdateSourceFiles();
                marker.addBytesToSource("ran\n", "{{stepName}}-ran.txt");
                const step = b.step("{{stepName}}", "Test step of ZigVS.Tests");
                step.dependOn(&marker.step);
            }

            """;

        /// <summary>A project that was built in Debug and ReleaseFast.</summary>
        static TestProject CreateBuiltProject(string buildZig, string projectFolder = "project")
        {
            TestProject project = TestProject.Create(projectFolder);
            project.WriteBuildZig(buildZig);
            foreach (string configuration in new[] { Debug, ReleaseFast })
            {
                project.CreateOutputFile(configuration, "game.exe");
                project.CreateOutputFile(configuration, "game.pdb");
                project.CreateEmptyFile(Path.Combine(project.IntermediateDirectory(configuration), "o", "0123456789abcdef0123456789abcdef", "game.obj"));
            }

            return project;
        }

        static ProcessRunResult RunClean(TestProject project, string configuredStep, string configuration = Debug)
        {
            ProcessCommand command = FolderModeCleanCommand.Create(new FolderModeCleanCommandRequest
            {
                ZigExePath = Zig.ExePath,
                Configuration = configuration,
                IntermediateDirectory = project.IntermediateDirectory(configuration),
                OutputDirectory = project.OutputDirectory(configuration),
                ConfiguredStep = configuredStep
            });

            return TestAssert.CompletesWithin(TimeSpan.FromMinutes(3), () => new ProcessRunner().RunAsync(new ProcessRunRequest
            {
                FileName = command.FileName,
                Arguments = command.Arguments,
                WorkingDirectory = project.Directory,
                Timeout = TimeSpan.FromMinutes(3)
            }, CancellationToken.None), "Clean");
        }

        static string Describe(ProcessRunResult result) =>
            $"{Environment.NewLine}Exit code: {result.ExitCode}{Environment.NewLine}stdout:{Environment.NewLine}{result.StandardOutput}{Environment.NewLine}stderr:{Environment.NewLine}{result.StandardError}";

        static void AssertDebugCleanedReleaseKept(TestProject project, ProcessRunResult result)
        {
            Assert.AreEqual(0, result.ExitCode, "Clean failed." + Describe(result));
            Assert.IsFalse(Directory.Exists(project.OutputDirectory(Debug)), "zig-out of Debug is still there." + Describe(result));
            Assert.IsFalse(Directory.Exists(project.IntermediateDirectory(Debug)), ".zig-cache of Debug is still there." + Describe(result));
            Assert.IsTrue(File.Exists(Path.Combine(project.OutputDirectory(ReleaseFast), "game.exe")), "Clean of Debug removed ReleaseFast output.");
            Assert.IsTrue(Directory.Exists(project.IntermediateDirectory(ReleaseFast)), "Clean of Debug removed the ReleaseFast cache.");
        }

        /// <summary>"uninstall" was the default of the option and is stored in almost every user's settings.</summary>
        [DataTestMethod]
        [DataRow("uninstall")]
        [DataRow("")]
        public void ProjectWithoutCleanStep_ConfigurationFoldersAreDeleted(string configuredStep)
        {
            using (TestProject project = CreateBuiltProject(BuildZig.SingleExe("game")))
            {
                ProcessRunResult result = RunClean(project, configuredStep);

                AssertDebugCleanedReleaseKept(project, result);
            }
        }

        [DataTestMethod]
        [DataRow("uninstall")]
        [DataRow("")]
        public void ProjectWithCleanStep_ProjectCleanStepRuns(string configuredStep)
        {
            using (TestProject project = CreateBuiltProject(BuildZigWithStep("clean")))
            {
                ProcessRunResult result = RunClean(project, configuredStep);

                Assert.AreEqual(0, result.ExitCode, "Clean failed." + Describe(result));
                Assert.IsTrue(File.Exists(Path.Combine(project.Directory, "clean-ran.txt")), "The project's clean step did not run." + Describe(result));
            }
        }

        [TestMethod]
        public void CleanOptionNamesAStep_ThatStepRuns()
        {
            using (TestProject project = CreateBuiltProject(BuildZigWithStep("wipe")))
            {
                ProcessRunResult result = RunClean(project, "wipe");

                Assert.AreEqual(0, result.ExitCode, "Clean failed." + Describe(result));
                Assert.IsTrue(File.Exists(Path.Combine(project.Directory, "wipe-ran.txt")), "The configured step did not run." + Describe(result));
            }
        }

        [TestMethod]
        public void ProjectPathWithSpacesAndSpecialCharacters_ConfigurationFoldersAreDeleted()
        {
            using (TestProject project = CreateBuiltProject(BuildZig.SingleExe("game"), @"R&D (Clean) 100% done!\my game"))
            {
                ProcessRunResult result = RunClean(project, "");

                AssertDebugCleanedReleaseKept(project, result);
            }
        }

        [TestMethod]
        public void FileInUse_CleanFailsAndNamesTheFolder()
        {
            using (TestProject project = CreateBuiltProject(BuildZig.SingleExe("game")))
            using (new FileStream(Path.Combine(project.OutputDirectory(Debug), "game.exe"), FileMode.Open, FileAccess.Read, FileShare.None))
            {
                ProcessRunResult result = RunClean(project, "");

                Assert.AreNotEqual(0, result.ExitCode, "Clean reported success although game.exe could not be deleted." + Describe(result));
                string text = result.StandardOutput + result.StandardError;
                TestAssert.Contains(text, "could not delete");
                TestAssert.Contains(text, project.OutputDirectory(Debug));
            }
        }

        [TestMethod]
        public void PathsLongerThanMaxPath_AreDeleted()
        {
            using (TestProject project = CreateBuiltProject(BuildZig.SingleExe("game")))
            {
                string deep = project.IntermediateDirectory(Debug);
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

                ProcessRunResult result = RunClean(project, "");

                AssertDebugCleanedReleaseKept(project, result);
            }
        }
    }
}
