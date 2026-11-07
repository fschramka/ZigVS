namespace ZigVS.Tests.Processes
{
    using System;
    using System.Diagnostics;
    using System.IO;
    using System.Threading;
    using Microsoft.VisualStudio.TestTools.UnitTesting;
    using ZigVS.CoreCompatibility;
    using ZigVS.CoreCompatibility.Processes;
    using ZigVS.Tests.Infrastructure;

    /// <summary>The process runner the capturer and Clean use, with real Windows processes (cmd.exe, ping.exe).</summary>
    [TestClass]
    public sealed class ProcessRunnerTests
    {
        static readonly string s_Cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        static readonly string s_Ping = Path.Combine(Environment.SystemDirectory, "PING.EXE");

        [TestMethod]
        public void CollectsExitCodeStdoutAndStderr()
        {
            var runner = new ProcessRunner();

            ProcessRunResult result = TestAssert.CompletesWithin(TimeSpan.FromSeconds(30), () => runner.RunAsync(new ProcessRunRequest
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
        public void ChildWritesMuchToStderr_DoesNotDeadlock()
        {
            // ~400 KB on stderr, far more than a pipe buffer, while stdout stays open until the end.
            const string line = "0123456789012345678901234567890123456789012345678901234567890123456789012345678901234567890123456789";
            var runner = new ProcessRunner();

            ProcessRunResult result = TestAssert.CompletesWithin(TimeSpan.FromSeconds(60), () => runner.RunAsync(new ProcessRunRequest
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
        public void ProcessExceedsTimeout_IsStoppedAndReportsTimeout()
        {
            var runner = new ProcessRunner();
            var stopwatch = Stopwatch.StartNew();

            // ping -n 30 takes about 29 s.
            ProcessRunResult result = TestAssert.CompletesWithin(TimeSpan.FromSeconds(20), () => runner.RunAsync(new ProcessRunRequest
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
