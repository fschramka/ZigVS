namespace ZigVS.Tests.Processes
{
    using System;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.VisualStudio.TestTools.UnitTesting;
    using ZigVS.CoreCompatibility;
    using ZigVS.CoreCompatibility.Processes;
    using ZigVS.Tests.Infrastructure;

    [TestClass]
    public sealed class ProcessRunnerTests
    {
        static readonly string s_Cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        static readonly string s_Ping = Path.Combine(Environment.SystemDirectory, "PING.EXE");

        [TestMethod]
        public async Task CollectsExitCodeStdoutAndStderrAsync()
        {
            var runner = new ProcessRunner();

            ProcessRunResult result = await TestAssert.CompletesWithinAsync(TimeSpan.FromSeconds(30), () => runner.RunAsync(new ProcessRunRequest
            {
                FileName = s_Cmd,
                Arguments = "/d /c \"echo out& echo err 1>&2& exit /b 3\"",
                WorkingDirectory = Environment.SystemDirectory
            }, CancellationToken.None), "cmd.exe");

            Assert.AreEqual(3, result.ExitCode);
            Assert.AreEqual("out", result.StandardOutput.Trim());
            Assert.AreEqual("err", result.StandardError.Trim());
            Assert.IsFalse(result.TimedOut);
        }

        [TestMethod]
        public async Task EnvironmentVariables_ReachTheProcessAsync()
        {
            var runner = new ProcessRunner();
            var request = new ProcessRunRequest
            {
                FileName = s_Cmd,
                Arguments = "/d /c \"echo %ZIGVS_TEST_VARIABLE%\"",
                WorkingDirectory = Environment.SystemDirectory,
                Timeout = TimeSpan.FromSeconds(30)
            };
            request.Environment["ZIGVS_TEST_VARIABLE"] = "level-editor";

            ProcessRunResult result = await TestAssert.CompletesWithinAsync(TimeSpan.FromSeconds(30), () => runner.RunAsync(request, CancellationToken.None), "cmd.exe");

            Assert.AreEqual("level-editor", result.StandardOutput.Trim());
        }

        [TestMethod]
        public async Task OutputLine_ReceivesEveryLineOfStdoutAndStderrWhileTheProcessRunsAsync()
        {
            var runner = new ProcessRunner();
            var lines = new System.Collections.Concurrent.ConcurrentQueue<string>();

            ProcessRunResult result = await TestAssert.CompletesWithinAsync(TimeSpan.FromSeconds(30), () => runner.RunAsync(new ProcessRunRequest
            {
                FileName = s_Cmd,
                Arguments = "/d /c \"echo first& echo second 1>&2& echo third\"",
                WorkingDirectory = Environment.SystemDirectory,
                Timeout = TimeSpan.FromSeconds(30),
                OutputLine = lines.Enqueue
            }, CancellationToken.None), "cmd.exe");

            Assert.AreEqual(0, result.ExitCode);
            CollectionAssert.AreEquivalent(new[] { "first", "second", "third" }, lines.Select(l => l.Trim()).ToArray());
        }

        [TestMethod]
        public async Task ChildWritesMuchToStderr_DoesNotDeadlockAsync()
        {
            const string line = "0123456789012345678901234567890123456789012345678901234567890123456789012345678901234567890123456789";
            var runner = new ProcessRunner();

            ProcessRunResult result = await TestAssert.CompletesWithinAsync(TimeSpan.FromSeconds(60), () => runner.RunAsync(new ProcessRunRequest
            {
                FileName = s_Cmd,
                Arguments = "/d /c \"for /L %i in (1,1,4000) do @echo " + line + " 1>&2\"",
                WorkingDirectory = Environment.SystemDirectory,
                Timeout = TimeSpan.FromMinutes(1)
            }, CancellationToken.None), "reading stdout and stderr one after the other (pipe deadlock)");

            Assert.AreEqual(0, result.ExitCode);
            Assert.IsTrue(result.StandardError.Length >= 4000 * line.Length, $"stderr has only {result.StandardError.Length} characters.");
        }

        [TestMethod]
        public async Task ProcessExceedsTimeout_IsStoppedAndReportsTimeoutAsync()
        {
            var runner = new ProcessRunner();
            var stopwatch = Stopwatch.StartNew();

            ProcessRunResult result = await TestAssert.CompletesWithinAsync(TimeSpan.FromSeconds(20), () => runner.RunAsync(new ProcessRunRequest
            {
                FileName = s_Ping,
                Arguments = "-n 30 127.0.0.1",
                WorkingDirectory = Environment.SystemDirectory,
                Timeout = TimeSpan.FromSeconds(2)
            }, CancellationToken.None), "the timeout of 2 s was ignored");

            Assert.IsTrue(result.TimedOut, "TimedOut is not set.");
            Assert.IsTrue(stopwatch.Elapsed < TimeSpan.FromSeconds(15), $"took {stopwatch.Elapsed.TotalSeconds:0} s");
        }
    }
}
