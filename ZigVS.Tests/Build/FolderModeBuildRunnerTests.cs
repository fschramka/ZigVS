namespace ZigVS.Tests.Build
{
    using System;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.VisualStudio.TestTools.UnitTesting;
    using ZigVS.CoreCompatibility;
    using ZigVS.CoreCompatibility.Build;
    using ZigVS.CoreCompatibility.Processes;
    using ZigVS.Tests.Infrastructure;

    [TestClass]
    public sealed class FolderModeBuildRunnerTests
    {
        static readonly TimeSpan s_Limit = TimeSpan.FromSeconds(30);

        static FolderModeBuildRequest Request() => new FolderModeBuildRequest
        {
            Command = new ProcessCommand { FileName = @"C:\zig\zig.exe", Arguments = "build" },
            WorkingDirectory = @"C:\Dev\Game",
            BuildFilePath = @"C:\Dev\Game\build.zig",
            Configuration = TestProject.Debug,
            ProgressInterval = TimeSpan.FromMilliseconds(20)
        };

        static ProcessRunResult Exit(int exitCode) => new ProcessRunResult { ExitCode = exitCode };

        static Task<FolderModeBuildResult> RunAsync(FolderModeBuildRunner runner, FolderModeBuildRequest request, CancellationToken cancellationToken) =>
            TestAssert.CompletesWithinAsync(s_Limit, () => runner.RunAsync(request, cancellationToken), "build");

        [TestMethod]
        public async Task SuccessfulBuild_ProgressStartsRisesAndReachesCompleteAsync()
        {
            var progress = new RecordingBuildProgress();
            var runner = new FolderModeBuildRunner(
                new FakeProcessRunner(async request =>
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(500));
                    return Exit(0);
                }),
                new RecordingOutput(),
                progress);

            FolderModeBuildResult result = await RunAsync(runner, Request(), CancellationToken.None);

            Assert.IsTrue(result.Success);
            int[] reports = progress.Reports.ToArray();
            Assert.AreEqual(FolderModeBuildRunner.StartPercent, reports.First());
            Assert.AreEqual(FolderModeBuildRunner.CompletePercent, reports.Last());
            Assert.IsTrue(reports.Any(p => p > FolderModeBuildRunner.StartPercent && p <= FolderModeBuildRunner.RunningLimitPercent),
                "The progress did not rise while zig was running: " + string.Join(", ", reports));
            CollectionAssert.AreEqual(reports.OrderBy(p => p).ToArray(), reports, "The progress went backwards: " + string.Join(", ", reports));
            Assert.IsTrue(progress.Completed);
        }

        [TestMethod]
        public async Task FailedBuild_ReportsExitCodeAndClearsProgressAsync()
        {
            var output = new RecordingOutput();
            var progress = new RecordingBuildProgress();
            var runner = new FolderModeBuildRunner(new FakeProcessRunner(request => Exit(3)), output, progress);

            FolderModeBuildResult result = await RunAsync(runner, Request(), CancellationToken.None);

            Assert.IsFalse(result.Success);
            Assert.AreEqual(3, result.ExitCode);
            TestAssert.Contains(output.Text, "Build failed");
            TestAssert.Contains(output.Text, "code 3");
            Assert.IsFalse(progress.Reports.Contains(FolderModeBuildRunner.CompletePercent));
            Assert.IsTrue(progress.Completed);
        }

        [TestMethod]
        public async Task ProcessOutput_IsWrittenToTheOutputAsync()
        {
            var output = new RecordingOutput();
            var runner = new FolderModeBuildRunner(
                new FakeProcessRunner(request =>
                {
                    request.OutputLine?.Invoke(@"C:\Dev\Game\src\main.zig:3:5: error: use of undeclared identifier 'foo'");
                    return Exit(1);
                }),
                output,
                new RecordingBuildProgress());

            await RunAsync(runner, Request(), CancellationToken.None);

            TestAssert.Contains(output.Text, @"src\main.zig:3:5: error: use of undeclared identifier 'foo'");
        }

        static Func<DateTime> Clock(params DateTime[] times)
        {
            int next = 0;
            return () => times[Math.Min(next++, times.Length - 1)];
        }

        [DataTestMethod]
        [DataRow("Build")]
        [DataRow("Rebuild")]
        [DataRow("Clean")]
        public async Task Output_StartsAndEndsLikeAVisualStudioBuildAsync(string name)
        {
            var output = new RecordingOutput();
            var runner = new FolderModeBuildRunner(
                new FakeProcessRunner(request => Exit(0)),
                output,
                new RecordingBuildProgress(),
                Clock(new DateTime(2026, 11, 8, 0, 29, 51, 120), new DateTime(2026, 11, 8, 0, 30, 0, 648)));
            FolderModeBuildRequest request = Request();
            request.Operation = (FolderModeOperation)Enum.Parse(typeof(FolderModeOperation), name);

            await RunAsync(runner, request, CancellationToken.None);

            CollectionAssert.AreEqual(
                new[]
                {
                    $"{name} started at 00:29...",
                    $"------ {name} started: C:\\Dev\\Game\\build.zig, Configuration: {TestProject.Debug} ------",
                    $"========== {name} completed at 00:30 and took 09.528 seconds =========="
                },
                output.Lines.ToArray());
        }

        [DataTestMethod]
        [DataRow(9528, "09.528 seconds")]
        [DataRow(59999, "59.999 seconds")]
        [DataRow(60000, "01:00 minutes")]
        [DataRow(75012, "01:15 minutes")]
        [DataRow(3599999, "59:59 minutes")]
        [DataRow(3600000, "01:00:00 hours")]
        [DataRow(3723000, "01:02:03 hours")]
        [DataRow(90000000, "25:00:00 hours")]
        public void Duration_IsSecondsThenMinutesThenHours(int milliseconds, string expected)
        {
            Assert.AreEqual(expected, FolderModeBuildRunner.Duration(TimeSpan.FromMilliseconds(milliseconds)));
        }

        [TestMethod]
        public async Task SuccessfulBuild_WritesNoSucceededLineBecauseVisualStudioWritesItAsync()
        {
            var output = new RecordingOutput();
            var runner = new FolderModeBuildRunner(new FakeProcessRunner(request => Exit(0)), output, new RecordingBuildProgress());

            await RunAsync(runner, Request(), CancellationToken.None);

            TestAssert.DoesNotContain(output.Text, "succeeded");
        }

        [TestMethod]
        public async Task CanceledBuild_ReportsCanceledAndClearsProgressAsync()
        {
            using (var cancellation = new CancellationTokenSource())
            {
                var output = new RecordingOutput();
                var progress = new RecordingBuildProgress();
                var runner = new FolderModeBuildRunner(
                    new FakeProcessRunner(async request =>
                    {
                        await Task.Delay(TimeSpan.FromMilliseconds(100));
                        cancellation.Cancel();
                        throw new OperationCanceledException(cancellation.Token);
                    }),
                    output,
                    progress);

                FolderModeBuildResult result = await RunAsync(runner, Request(), cancellation.Token);

                Assert.IsTrue(result.Canceled);
                Assert.IsFalse(result.Success);
                TestAssert.Contains(output.Text, "Build canceled");
                Assert.IsTrue(progress.Completed);
            }
        }

        [TestMethod]
        public async Task ErrorLinesInTheOutput_AreCollectedOnceAsDiagnosticsAsync()
        {
            var runner = new FolderModeBuildRunner(
                new FakeProcessRunner(request =>
                {
                    request.OutputLine?.Invoke(@"src\main.zig:2:5: error: use of undeclared identifier 'foo'");
                    request.OutputLine?.Invoke("    foo();");
                    request.OutputLine?.Invoke(@"    src\main.zig:1:1: note: declared here");
                    request.OutputLine?.Invoke(@"src\main.zig:2:5: error: use of undeclared identifier 'foo'");
                    return Exit(1);
                }),
                new RecordingOutput(),
                new RecordingBuildProgress());

            FolderModeBuildResult result = await RunAsync(runner, Request(), CancellationToken.None);

            Assert.AreEqual(1, result.Diagnostics.Count, string.Join(" | ", result.Diagnostics.Select(d => d.Message)));
            ZigDiagnostic diagnostic = result.Diagnostics[0];
            Assert.AreEqual(ZigDiagnosticSeverity.Error, diagnostic.Severity);
            Assert.AreEqual(@"C:\Dev\Game\src\main.zig", diagnostic.File);
            Assert.AreEqual(2, diagnostic.Line);
            Assert.AreEqual(5, diagnostic.Column);
        }

        [TestMethod]
        public async Task ErrorFromSubBuild_FileIsInTheSubBuildFolderAsync()
        {
            using (TestProject solution = TestProject.Create("solution"))
            {
                string appMain = solution.WriteFile("app/src/main.zig", TestProject.MainZig);
                var runner = new FolderModeBuildRunner(
                    new FakeProcessRunner(request =>
                    {
                        request.OutputLine?.Invoke("install");
                        request.OutputLine?.Invoke("+- install app");
                        request.OutputLine?.Invoke("   +- compile exe app debug native 1 errors");
                        request.OutputLine?.Invoke(@"src\main.zig:65:18: error: expected ';' after statement");
                        request.OutputLine?.Invoke("    try app.run()");
                        request.OutputLine?.Invoke("                 ^");
                        request.OutputLine?.Invoke("error: 1 compilation errors");
                        request.OutputLine?.Invoke(@"failed command: ""C:\\zig\\zig.exe"" build-exe -Odebug ""-Mroot=src\\main.zig"" --cache-dir .zig-cache --global-cache-dir ""C:\\Users\\Dev\\AppData\\Local\\zig"" --build-root . --name app --zig-lib-dir ""C:\\zig\\lib\\"" --listen=-");
                        request.OutputLine?.Invoke("");
                        request.OutputLine?.Invoke("Build Summary: 0/3 steps succeeded (1 failed)");
                        request.OutputLine?.Invoke("install transitive failure");
                        request.OutputLine?.Invoke("+- install app transitive failure");
                        request.OutputLine?.Invoke("   +- compile exe app debug native 1 errors");
                        request.OutputLine?.Invoke("");
                        request.OutputLine?.Invoke("error: the following build command exited with code 1:");
                        request.OutputLine?.Invoke(@"C:\Users\Dev\AppData\Local\zig\o\e88e4d1af1d5491ebbc155b9ac71410b\maker.exe build --zig-lib=C:\zig\lib --zig=C:\zig\zig.exe --global-cache=C:\Users\Dev\AppData\Local\zig --seed=0xa67eb4e0");
                        request.OutputLine?.Invoke("install");
                        request.OutputLine?.Invoke(@"+- run C:\zig\zig.exe failure");
                        request.OutputLine?.Invoke("error: process exited with code 1");
                        request.OutputLine?.Invoke(@"failed command: cd app && ""C:\\zig\\zig.exe"" build");
                        return Exit(1);
                    }),
                    new RecordingOutput(),
                    new RecordingBuildProgress());
                FolderModeBuildRequest request = Request();
                request.WorkingDirectory = solution.Directory;
                request.BuildFilePath = solution.BuildFilePath;

                FolderModeBuildResult result = await RunAsync(runner, request, CancellationToken.None);

                Assert.AreEqual(1, result.Diagnostics.Count, string.Join(" | ", result.Diagnostics.Select(d => d.Message)));
                Assert.AreEqual(appMain, result.Diagnostics[0].File);
                Assert.AreEqual(65, result.Diagnostics[0].Line);
                Assert.AreEqual(18, result.Diagnostics[0].Column);
            }
        }

        [TestMethod]
        [TestCategory("Integration")]
        public async Task RealZigBuildWithCompileError_ErrorIsADiagnosticWithFileAndLineAsync()
        {
            using (TestProject project = TestProject.Create())
            {
                project.WriteBuildZig(BuildZig.SingleExe("game"));
                string mainZig = project.WriteFile("src/main.zig", "pub fn main() void {\n    zigvs_undeclared_identifier();\n}\n");
                var output = new RecordingOutput();
                var runner = new FolderModeBuildRunner(new ProcessRunner(), output, new RecordingBuildProgress());

                FolderModeBuildResult result = await TestAssert.CompletesWithinAsync(TimeSpan.FromMinutes(4), () => runner.RunAsync(new FolderModeBuildRequest
                {
                    Command = new ProcessCommand
                    {
                        FileName = Zig.ExePath,
                        Arguments = FolderModeBuildArguments.Create(
                            TestProject.Debug,
                            project.IntermediateDirectory,
                            project.OutputDirectory(TestProject.Debug))
                    },
                    WorkingDirectory = project.Directory,
                    BuildFilePath = project.BuildFilePath,
                    Configuration = TestProject.Debug
                }, CancellationToken.None), "zig build");

                Assert.IsFalse(result.Success);
                ZigDiagnostic? diagnostic = result.Diagnostics.FirstOrDefault(d => d.Message.Contains("zigvs_undeclared_identifier"));
                Assert.IsNotNull(diagnostic, "No diagnostic for the compile error. Output:" + Environment.NewLine + output.Text);
                Assert.AreEqual(ZigDiagnosticSeverity.Error, diagnostic!.Severity);
                TestAssert.SamePath(mainZig, diagnostic.File);
                Assert.AreEqual(2, diagnostic.Line);
                Assert.AreEqual(5, diagnostic.Column);
            }
        }

        [TestMethod]
        [TestCategory("Integration")]
        public async Task RealZigSubBuildWithCompileError_ErrorFileIsInTheSubBuildFolderAsync()
        {
            using (TestProject solution = TestProject.Create("solution"))
            {
                solution.WriteBuildZig(BuildZig.SubBuild("app"));
                solution.WriteFile("app/build.zig", BuildZig.SingleExe("app"));
                string appMain = solution.WriteFile("app/src/main.zig", "pub fn main() void {\n    zigvs_undeclared_identifier();\n}\n");
                var output = new RecordingOutput();
                var runner = new FolderModeBuildRunner(new ProcessRunner(), output, new RecordingBuildProgress());

                FolderModeBuildResult result = await TestAssert.CompletesWithinAsync(TimeSpan.FromMinutes(4), () => runner.RunAsync(new FolderModeBuildRequest
                {
                    Command = new ProcessCommand
                    {
                        FileName = Zig.ExePath,
                        Arguments = FolderModeBuildArguments.Create(
                            TestProject.Debug,
                            solution.IntermediateDirectory,
                            solution.OutputDirectory(TestProject.Debug))
                    },
                    WorkingDirectory = solution.Directory,
                    BuildFilePath = solution.BuildFilePath,
                    Configuration = TestProject.Debug
                }, CancellationToken.None), "zig build");

                Assert.IsFalse(result.Success);
                ZigDiagnostic? diagnostic = result.Diagnostics.FirstOrDefault(d => d.Message.Contains("zigvs_undeclared_identifier"));
                Assert.IsNotNull(diagnostic, "No diagnostic for the compile error. Output:" + Environment.NewLine + output.Text);
                TestAssert.SamePath(appMain, diagnostic!.File, output.Text);
                Assert.AreEqual(2, diagnostic.Line);
                Assert.AreEqual(5, diagnostic.Column);
            }
        }

        [TestMethod]
        [TestCategory("Integration")]
        public async Task RealZigBuild_ExeIsBuiltAndProgressCompletesAsync()
        {
            using (TestProject project = TestProject.Create())
            {
                project.WriteBuildZig(BuildZig.SingleExe("game"));
                var output = new RecordingOutput();
                var progress = new RecordingBuildProgress();
                var runner = new FolderModeBuildRunner(new ProcessRunner(), output, progress);

                FolderModeBuildResult result = await TestAssert.CompletesWithinAsync(TimeSpan.FromMinutes(4), () => runner.RunAsync(new FolderModeBuildRequest
                {
                    Command = new ProcessCommand
                    {
                        FileName = Zig.ExePath,
                        Arguments = FolderModeBuildArguments.Create(
                            TestProject.Debug,
                            project.IntermediateDirectory,
                            project.OutputDirectory(TestProject.Debug))
                    },
                    WorkingDirectory = project.Directory,
                    BuildFilePath = project.BuildFilePath,
                    Configuration = TestProject.Debug
                }, CancellationToken.None), "zig build");

                Assert.IsTrue(result.Success, "zig build failed:" + Environment.NewLine + output.Text);
                string exe = Path.Combine(project.OutputDirectory(TestProject.Debug), "game.exe");
                Assert.IsTrue(File.Exists(exe) && new FileInfo(exe).Length > 0, "game.exe was not built.");
                Assert.AreEqual(FolderModeBuildRunner.CompletePercent, progress.Reports.Last());
                Assert.IsTrue(progress.Completed);
            }
        }
    }
}
