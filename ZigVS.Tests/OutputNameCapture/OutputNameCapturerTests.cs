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

    /// <summary>
    /// Output name capturer with a fake process runner: what it starts, how it reads the answer and what
    /// it reports. A placeholder file stands in for zig.exe; no zig is needed.
    /// </summary>
    [TestClass]
    public sealed class OutputNameCapturerTests
    {
        static readonly TimeSpan s_Limit = TimeSpan.FromSeconds(30);

        /// <summary>A project with build.zig, its Debug intermediate directory and a placeholder zig.exe.</summary>
        static (TestProject Project, string ZigExe) CreateProject(string projectFolder = "project")
        {
            TestProject project = TestProject.Create(projectFolder);
            project.WriteBuildZig(BuildZig.SingleExe("game"));
            project.CreateIntermediateDirectory(TestProject.Debug);
            string zigExe = project.CreateEmptyFile(Path.Combine(project.Directory, "toolchain", "zig.exe"));
            return (project, zigExe);
        }

        static OutputNameCaptureResult Capture(IOutputNameCapturer capturer, OutputNameCaptureRequest request) =>
            TestAssert.CompletesWithin(s_Limit, () => capturer.CaptureAsync(request, CancellationToken.None), "output name capture");

        static ProcessRunResult Exit(int exitCode, string stdout = "", string stderr = "") =>
            new ProcessRunResult { ExitCode = exitCode, StandardOutput = stdout, StandardError = stderr };

        /// <summary>
        /// The capturer of ZigVS ≤ 0.16.0.2 runs "&lt;intermediate dir&gt;\BuildInfo.exe" after compiling it. A test
        /// that is about what happens *after* that step creates the file, so the old code gets that far.
        /// </summary>
        static string CreateLegacyCapturerExe(TestProject project) =>
            project.CreateEmptyFile(Path.Combine(project.IntermediateDirectory(TestProject.Debug), "BuildInfo.exe"));

        [TestMethod]
        public void CapturerFailsAfterAnEarlierSuccess_DoesNotAnswerWithOldName()
        {
            (TestProject project, string zigExe) = CreateProject();
            using (project)
            {
                // Left over from Monday's successful capture.
                CreateLegacyCapturerExe(project);
                var runner = new FakeProcessRunner(request =>
                    request.FileName.EndsWith("BuildInfo.exe", StringComparison.OrdinalIgnoreCase)
                        ? Exit(0, stdout: "game.exe")
                        : Exit(1, stderr: "error: unable to load 'common.zig': FileNotFound"));
                var capturer = new OutputNameCapturer(runner, new RecordingOutput());

                OutputNameCaptureResult result = Capture(capturer, project.CaptureRequest(TestProject.Debug, zigExe));

                Assert.IsFalse(result.Success, $"zig failed, but the capture succeeded with <{result.Value}>.");
                TestAssert.DoesNotContain(result.Value, "game.exe");
            }
        }

        [TestMethod]
        public void ProjectPathWithSpaces_PathsArriveAsOneArgument()
        {
            (TestProject project, string zigExe) = CreateProject(@"My Projects\Game Project");
            using (project)
            {
                var runner = new FakeProcessRunner(request => Exit(1));
                var capturer = new OutputNameCapturer(runner, new RecordingOutput());
                OutputNameCaptureRequest request = project.CaptureRequest(TestProject.Debug, zigExe);

                Capture(capturer, request);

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
        public void CaptureAsync_DoesNotBlockTheCallerWhileZigRuns()
        {
            (TestProject project, string zigExe) = CreateProject();
            using (project)
            {
                CreateLegacyCapturerExe(project);
                var zigFinished = new TaskCompletionSource<ProcessRunResult>();
                var runner = new FakeProcessRunner(request => zigFinished.Task);
                var capturer = new OutputNameCapturer(runner, new RecordingOutput());
                // zig "runs" for 3 seconds.
                Task.Delay(TimeSpan.FromSeconds(3)).ContinueWith(_ => zigFinished.TrySetResult(Exit(1)));

                var stopwatch = Stopwatch.StartNew();
                Task<OutputNameCaptureResult> capture = capturer.CaptureAsync(project.CaptureRequest(TestProject.Debug, zigExe), CancellationToken.None);
                stopwatch.Stop();

                Assert.IsTrue(capture.Wait(s_Limit), "capture did not finish");
                Assert.IsTrue(stopwatch.Elapsed < TimeSpan.FromSeconds(1),
                    $"CaptureAsync blocked its caller for {stopwatch.Elapsed.TotalSeconds:0.0} s while zig was running.");
            }
        }

        [TestMethod]
        public void ExceptionDuringCapture_IsReportedInResultAndOutput()
        {
            (TestProject project, string zigExe) = CreateProject();
            using (project)
            {
                var runner = new FakeProcessRunner(new Func<ProcessRunRequest, ProcessRunResult>(request =>
                    throw new IOException("The process cannot access the file because it is being used by another process.")));
                var output = new RecordingOutput();
                var capturer = new OutputNameCapturer(runner, output);

                OutputNameCaptureResult result = Capture(capturer, project.CaptureRequest(TestProject.Debug, zigExe));

                Assert.IsFalse(result.Success);
                TestAssert.Contains(result.Message, "being used by another process", "The result does not say why the capture failed.");
                TestAssert.Contains(output.Text, "being used by another process", "The Output window does not say why the capture failed.");
            }
        }

        [TestMethod]
        public void BuildZigPrintsToStdout_LastLineIsTheAnswer()
        {
            (TestProject project, string zigExe) = CreateProject();
            using (project)
            {
                CreateLegacyCapturerExe(project);
                const string exePath = @"C:\Dev\Game\zig-out\x86_64-windows-Debug\game.exe";
                var runner = new FakeProcessRunner(request => Exit(0, stdout: "using vendored SDK\r\n" + exePath + "\r\n\r\n"));
                var capturer = new OutputNameCapturer(runner, new RecordingOutput());

                OutputNameCaptureResult result = Capture(capturer, project.CaptureRequest(TestProject.Debug, zigExe));

                Assert.IsTrue(result.Success);
                Assert.AreEqual(exePath, result.Value);
            }
        }

        const string ZigCompileError = "error: struct 'Graph' has no member named 'time_report'";

        static RecordingOutput CaptureWithCompileError()
        {
            (TestProject project, string zigExe) = CreateProject();
            using (project)
            {
                var runner = new FakeProcessRunner(request => Exit(1, stderr: ZigCompileError));
                var output = new RecordingOutput();
                var capturer = new OutputNameCapturer(runner, output);

                OutputNameCaptureResult result = Capture(capturer, project.CaptureRequest(TestProject.Debug, zigExe));

                Assert.IsFalse(result.Success);
                TestAssert.Contains(output.Text, ZigCompileError, "zig's error is not shown.");
                return output;
            }
        }

        [TestMethod]
        public void CapturerFails_MessageSpellsBuildOutputFileNameCorrectly()
        {
            RecordingOutput output = CaptureWithCompileError();

            TestAssert.DoesNotContain(output.Text, "bold output");
            TestAssert.Contains(output.Text, "build output file name");
        }

        [TestMethod]
        public void CapturerFails_MessageNamesZigVersionTheCapturerIsWrittenFor()
        {
            RecordingOutput output = CaptureWithCompileError();

            TestAssert.Contains(output.Text, "0.16.0");
        }
    }
}
