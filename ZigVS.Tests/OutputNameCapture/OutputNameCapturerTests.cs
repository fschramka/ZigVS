namespace ZigVS.Tests.OutputNameCapture
{
    using System;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.VisualStudio.TestTools.UnitTesting;
    using ZigVS.CoreCompatibility;
    using ZigVS.CoreCompatibility.Build;
    using ZigVS.Tests.Infrastructure;

    [TestClass]
    public sealed class OutputNameCapturerTests
    {
        static readonly TimeSpan s_Limit = TimeSpan.FromSeconds(30);

        static (TestProject Project, string ZigExe) CreateProject(string projectFolder = "project")
        {
            TestProject project = TestProject.Create(projectFolder);
            project.WriteBuildZig(BuildZig.SingleExe("game"));
            project.CreateIntermediateDirectory();
            string zigExe = project.CreateEmptyFile(Path.Combine(project.Directory, "toolchain", "zig.exe"));
            return (project, zigExe);
        }

        static Task<OutputNameCaptureResult> RunCaptureAsync(IOutputNameCapturer capturer, OutputNameCaptureRequest request) =>
            TestAssert.CompletesWithinAsync(s_Limit, () => capturer.CaptureAsync(request, CancellationToken.None), "output name capture");

        static ProcessRunResult Exit(int exitCode, string stdout = "", string stderr = "") =>
            new ProcessRunResult { ExitCode = exitCode, StandardOutput = stdout, StandardError = stderr };

        [TestMethod]
        public async Task CapturerFailsAfterAnEarlierSuccess_DoesNotAnswerWithOldNameAsync()
        {
            (TestProject project, string zigExe) = CreateProject();
            using (project)
            {
                int runs = 0;
                var runner = new FakeProcessRunner(request => ++runs == 1
                    ? Exit(0, stdout: @"C:\Dev\Game\zig-out\x86_64-windows-debug\game.exe")
                    : Exit(1, stderr: "error: unable to load 'common.zig': FileNotFound"));
                var capturer = new OutputNameCapturer(runner, new RecordingOutput());

                OutputNameCaptureResult first = await RunCaptureAsync(capturer, project.CaptureRequest(TestProject.Debug, zigExe));
                OutputNameCaptureResult second = await RunCaptureAsync(capturer, project.CaptureRequest(TestProject.Debug, zigExe));

                Assert.IsTrue(first.Success);
                Assert.IsFalse(second.Success, $"zig failed, but the capture succeeded with <{second.Value}>.");
                TestAssert.DoesNotContain(second.Value, "game.exe");
            }
        }

        [TestMethod]
        public async Task ProjectPathWithSpaces_PathsArriveAsOneArgumentAsync()
        {
            (TestProject project, string zigExe) = CreateProject(@"My Projects\Game Project");
            using (project)
            {
                var runner = new FakeProcessRunner(request => Exit(1));
                var capturer = new OutputNameCapturer(runner, new RecordingOutput());
                OutputNameCaptureRequest request = project.CaptureRequest(TestProject.Debug, zigExe);

                await RunCaptureAsync(capturer, request);

                ProcessRunRequest zigRequest = runner.RequestsFor(zigExe).FirstOrDefault()
                    ?? throw new AssertFailedException("zig was not started.");
                string[] arguments = WindowsCommandLine.Split(zigRequest.Arguments);
                Assert.IsTrue(
                    arguments.Any(a => a.StartsWith(request.IntermediateDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)),
                    "No argument contains the capturer file in the intermediate directory as a whole. Arguments zig receives:" +
                    Environment.NewLine + string.Join(Environment.NewLine, arguments.Select(a => "  [" + a + "]")));
            }
        }

        [TestMethod]
        public async Task Capture_RunsTheCapturerWithZigRunAndPassesZigExeAndBuildArgumentsAsync()
        {
            (TestProject project, string zigExe) = CreateProject();
            using (project)
            {
                var runner = new FakeProcessRunner(request => Exit(1));
                var capturer = new OutputNameCapturer(runner, new RecordingOutput());
                OutputNameCaptureRequest request = project.CaptureRequest(TestProject.Debug, zigExe);

                await RunCaptureAsync(capturer, request);

                string capturerFile = Path.Combine(request.IntermediateDirectory, OutputNameCapturer.RunnerFileName);
                Assert.AreEqual(OutputNameCapturerCode.Default, File.ReadAllText(capturerFile), "The capturer file does not hold the capturer.");
                string[] arguments = WindowsCommandLine.Split(runner.RequestsFor(zigExe).Single().Arguments);
                CollectionAssert.AreEqual(
                    new[]
                    {
                        "run", capturerFile,
                        "--cache-dir", request.IntermediateDirectory,
                        "--",
                        zigExe,
                        "--build-file", request.BuildFilePath,
                        "-Dtarget=x86_64-windows",
                        "-Doptimize=debug",
                        "--cache-dir", request.IntermediateDirectory,
                        "--prefix-exe-dir", request.OutputDirectory
                    },
                    arguments,
                    "Arguments zig receives: [" + string.Join("] [", arguments) + "]");
            }
        }

        [TestMethod]
        public async Task CaptureAsync_DoesNotBlockTheCallerWhileZigRunsAsync()
        {
            (TestProject project, string zigExe) = CreateProject();
            using (project)
            {
                var runner = new FakeProcessRunner(async request =>
                {
                    await Task.Delay(TimeSpan.FromSeconds(3));
                    return Exit(1);
                });
                var capturer = new OutputNameCapturer(runner, new RecordingOutput());

                TimeSpan blocked = TimeSpan.Zero;
                OutputNameCaptureResult result = await TestAssert.CompletesWithinAsync(s_Limit, async () =>
                {
                    var stopwatch = Stopwatch.StartNew();
                    Task<OutputNameCaptureResult> capture = capturer.CaptureAsync(project.CaptureRequest(TestProject.Debug, zigExe), CancellationToken.None);
                    blocked = stopwatch.Elapsed;
                    return await capture;
                }, "output name capture");

                Assert.IsTrue(blocked < TimeSpan.FromSeconds(1),
                    $"CaptureAsync blocked its caller for {blocked.TotalSeconds:0.0} s while zig was running.");
                Assert.IsFalse(result.Success, "zig failed (exit code 1), but the capture succeeded.");
            }
        }

        [TestMethod]
        public async Task ExceptionDuringCapture_IsReportedInResultAndOutputAsync()
        {
            (TestProject project, string zigExe) = CreateProject();
            using (project)
            {
                var runner = new FakeProcessRunner(new Func<ProcessRunRequest, ProcessRunResult>(request =>
                    throw new IOException("The process cannot access the file because it is being used by another process.")));
                var output = new RecordingOutput();
                var capturer = new OutputNameCapturer(runner, output);

                OutputNameCaptureResult result = await RunCaptureAsync(capturer, project.CaptureRequest(TestProject.Debug, zigExe));

                Assert.IsFalse(result.Success);
                TestAssert.Contains(result.Message, "being used by another process", "The result does not say why the capture failed.");
                TestAssert.Contains(output.Text, "being used by another process", "The Output window does not say why the capture failed.");
            }
        }

        [TestMethod]
        public async Task BuildZigPrintsToStdout_LastLineIsTheAnswerAsync()
        {
            (TestProject project, string zigExe) = CreateProject();
            using (project)
            {
                const string exePath = @"C:\Dev\Game\zig-out\x86_64-windows-debug\game.exe";
                var runner = new FakeProcessRunner(request => Exit(0, stdout: "using vendored SDK\r\n" + exePath + "\r\n\r\n"));
                var capturer = new OutputNameCapturer(runner, new RecordingOutput());

                OutputNameCaptureResult result = await RunCaptureAsync(capturer, project.CaptureRequest(TestProject.Debug, zigExe));

                Assert.IsTrue(result.Success);
                Assert.AreEqual(exePath, result.Value);
            }
        }

        [TestMethod]
        public async Task DebugArtifactName_IsPassedToZigInTheEnvironmentAsync()
        {
            (TestProject project, string zigExe) = CreateProject();
            using (project)
            {
                var runner = new FakeProcessRunner(request => Exit(0, stdout: @"C:\Dev\Game\zig-out\x86_64-windows-debug\level-editor.exe"));
                var capturer = new OutputNameCapturer(runner, new RecordingOutput());
                OutputNameCaptureRequest request = project.CaptureRequest(TestProject.Debug, zigExe);
                request.DebugArtifactName = " level-editor ";

                await RunCaptureAsync(capturer, request);

                ProcessRunRequest zigRequest = runner.RequestsFor(zigExe).Single();
                Assert.IsTrue(zigRequest.Environment.TryGetValue(OutputNameCapturer.DebugArtifactVariable, out string? value),
                    OutputNameCapturer.DebugArtifactVariable + " is not set.");
                Assert.AreEqual("level-editor", value);
            }
        }

        [TestMethod]
        public async Task NoDebugArtifactName_EnvironmentVariableIsNotSetAsync()
        {
            (TestProject project, string zigExe) = CreateProject();
            using (project)
            {
                var runner = new FakeProcessRunner(request => Exit(0, stdout: @"C:\Dev\Game\zig-out\x86_64-windows-debug\game.exe"));
                var capturer = new OutputNameCapturer(runner, new RecordingOutput());

                await RunCaptureAsync(capturer, project.CaptureRequest(TestProject.Debug, zigExe));

                Assert.IsFalse(runner.RequestsFor(zigExe).Single().Environment.ContainsKey(OutputNameCapturer.DebugArtifactVariable));
            }
        }

        const string ZigCompileError = "error: struct 'Graph' has no member named 'time_report'";

        static async Task<RecordingOutput> CaptureWithCompileErrorAsync()
        {
            (TestProject project, string zigExe) = CreateProject();
            using (project)
            {
                var runner = new FakeProcessRunner(request => Exit(1, stderr: ZigCompileError));
                var output = new RecordingOutput();
                var capturer = new OutputNameCapturer(runner, output);

                OutputNameCaptureResult result = await RunCaptureAsync(capturer, project.CaptureRequest(TestProject.Debug, zigExe));

                Assert.IsFalse(result.Success);
                TestAssert.Contains(output.Text, ZigCompileError, "zig's error is not shown.");
                return output;
            }
        }

        [TestMethod]
        public async Task CapturerFails_MessageSpellsBuildOutputFileNameCorrectlyAsync()
        {
            RecordingOutput output = await CaptureWithCompileErrorAsync();

            TestAssert.DoesNotContain(output.Text, "bold output");
            TestAssert.Contains(output.Text, "build output file name");
        }

        [TestMethod]
        public async Task CapturerFails_MessageNamesZigVersionTheCapturerIsWrittenForAsync()
        {
            RecordingOutput output = await CaptureWithCompileErrorAsync();

            TestAssert.Contains(output.Text, "0.17.1");
        }
    }
}
