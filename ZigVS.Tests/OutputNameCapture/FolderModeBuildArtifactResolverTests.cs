namespace ZigVS.Tests.OutputNameCapture
{
    using System;
    using System.IO;
    using System.Threading;
    using Microsoft.VisualStudio.TestTools.UnitTesting;
    using ZigVS.CoreCompatibility;
    using ZigVS.CoreCompatibility.Build;
    using ZigVS.Tests.Infrastructure;

    /// <summary>The resolver with a fake capturer: where it looks for the exe and what it reports.</summary>
    [TestClass]
    public sealed class FolderModeBuildArtifactResolverTests
    {
        static BuildArtifactResolutionResult Resolve(OutputNameCaptureResult capture, BuildArtifactResolutionRequest request, RecordingOutput output)
        {
            var resolver = new FolderModeBuildArtifactResolver(new FakeOutputNameCapturer(capture), output);
            return TestAssert.CompletesWithin(TimeSpan.FromSeconds(30), () => resolver.ResolveAsync(request, CancellationToken.None), "resolve");
        }

        [TestMethod]
        public void CapturerReturnsFileName_ExeInOutputDirectoryIsFound()
        {
            using (TestProject project = TestProject.Create())
            {
                string exe = project.CreateOutputFile(TestProject.Debug, "game.exe");
                var output = new RecordingOutput();

                BuildArtifactResolutionResult result = Resolve(
                    new OutputNameCaptureResult { Success = true, Value = "game.exe" },
                    project.ResolutionRequest(TestProject.Debug, "zig.exe"),
                    output);

                TestAssert.ResolvedByCapturer(result, exe, output);
            }
        }

        [TestMethod]
        public void CapturerReturnsFullPath_ThatFileIsFound()
        {
            using (TestProject project = TestProject.Create())
            {
                string exe = project.CreateEmptyFile(Path.Combine(project.Directory, TestProject.OutputDirectoryName, "tools", "converter.exe"));
                var output = new RecordingOutput();

                BuildArtifactResolutionResult result = Resolve(
                    new OutputNameCaptureResult { Success = true, Value = exe },
                    project.ResolutionRequest(TestProject.Debug, "zig.exe"),
                    output);

                TestAssert.ResolvedByCapturer(result, exe, output);
            }
        }

        [TestMethod]
        public void CapturerFails_FallbackIsAnnouncedWithTheReason()
        {
            using (TestProject project = TestProject.Create("streamSource"))
            {
                // The folder name fallback happens to exist, so debugging would start without anyone noticing.
                string fallbackExe = project.CreateOutputFile(TestProject.Debug, "streamSource.exe");
                var output = new RecordingOutput();

                BuildArtifactResolutionResult result = Resolve(
                    new OutputNameCaptureResult
                    {
                        Success = false,
                        Message = "zig build exited with code 1.",
                        StandardError = "error: root source file struct 'BuildInfo' has no member named 'dependencies'"
                    },
                    project.ResolutionRequest(TestProject.Debug, "zig.exe"),
                    output);

                Assert.IsTrue(result.Success);
                Assert.AreEqual(ArtifactNameSource.FolderNameFallback, result.NameSource);
                TestAssert.SamePath(fallbackExe, result.ArtifactPath);
                TestAssert.Contains(output.Text, "Output name capturer failed");
                TestAssert.Contains(output.Text, "'streamSource'");
                TestAssert.Contains(output.Text, "zig build exited with code 1.");
                // zig's stderr is written by the capturer itself (see OutputNameCapturerTests), not repeated here.
            }
        }

        [TestMethod]
        public void CapturerFailsAndFallbackIsMissing_ResultSaysTheCapturerFailed()
        {
            using (TestProject project = TestProject.Create("backend"))
            {
                project.CreateOutputFile(TestProject.Debug, "server.exe");
                var output = new RecordingOutput();

                BuildArtifactResolutionResult result = Resolve(
                    new OutputNameCaptureResult { Success = false, Message = "zig build exited with code 1." },
                    project.ResolutionRequest(TestProject.Debug, "zig.exe"),
                    output);

                Assert.IsFalse(result.Success);
                TestAssert.Contains(output.Text, "Output name capturer failed");
                TestAssert.Contains(output.Text, "zig build exited with code 1.");
            }
        }
    }
}
