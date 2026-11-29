namespace ZigVS.Tests.OutputNameCapture
{
    using System;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.VisualStudio.TestTools.UnitTesting;
    using ZigVS.CoreCompatibility;
    using ZigVS.CoreCompatibility.Build;
    using ZigVS.Tests.Infrastructure;

    [TestClass]
    public sealed class FolderModeBuildArtifactResolverTests
    {
        static Task<BuildArtifactResolutionResult> ResolveAsync(OutputNameCaptureResult capture, BuildArtifactResolutionRequest request, RecordingOutput output)
        {
            var resolver = new FolderModeBuildArtifactResolver(new FakeOutputNameCapturer(capture), output);
            return TestAssert.CompletesWithinAsync(TimeSpan.FromSeconds(30), () => resolver.ResolveAsync(request, CancellationToken.None), "resolve");
        }

        [TestMethod]
        public async Task CapturerReturnsFileName_ExeInOutputDirectoryIsFoundAsync()
        {
            using (TestProject project = TestProject.Create())
            {
                string exe = project.CreateOutputFile(TestProject.Debug, "game.exe");
                var output = new RecordingOutput();

                BuildArtifactResolutionResult result = await ResolveAsync(
                    new OutputNameCaptureResult { Success = true, Value = "game.exe" },
                    project.ResolutionRequest(TestProject.Debug, "zig.exe"),
                    output);

                TestAssert.ResolvedByCapturer(result, exe, output);
            }
        }

        [TestMethod]
        public async Task CapturerReturnsFullPath_ThatFileIsFoundAsync()
        {
            using (TestProject project = TestProject.Create())
            {
                string exe = project.CreateEmptyFile(Path.Combine(project.Directory, TestProject.OutputDirectoryName, "tools", "converter.exe"));
                var output = new RecordingOutput();

                BuildArtifactResolutionResult result = await ResolveAsync(
                    new OutputNameCaptureResult { Success = true, Value = exe },
                    project.ResolutionRequest(TestProject.Debug, "zig.exe"),
                    output);

                TestAssert.ResolvedByCapturer(result, exe, output);
            }
        }

        [TestMethod]
        public async Task CapturerFails_FallbackIsAnnouncedWithTheReasonAsync()
        {
            using (TestProject project = TestProject.Create("streamSource"))
            {
                string fallbackExe = project.CreateOutputFile(TestProject.Debug, "streamSource.exe");
                var output = new RecordingOutput();

                BuildArtifactResolutionResult result = await ResolveAsync(
                    new OutputNameCaptureResult
                    {
                        Success = false,
                        Message = "The output name capturer exited with code 1.",
                        StandardError = "error: root source file struct 'BuildInfo' has no member named 'dependencies'"
                    },
                    project.ResolutionRequest(TestProject.Debug, "zig.exe"),
                    output);

                Assert.IsTrue(result.Success);
                Assert.AreEqual(ArtifactNameSource.FolderNameFallback, result.NameSource);
                TestAssert.SamePath(fallbackExe, result.ArtifactPath);
                TestAssert.Contains(output.Text, "Output name capturer failed");
                TestAssert.Contains(output.Text, "'streamSource'");
                TestAssert.Contains(output.Text, "The output name capturer exited with code 1.");
            }
        }

        [TestMethod]
        public async Task CapturerFailsAndFallbackIsMissing_ResultSaysTheCapturerFailedAsync()
        {
            using (TestProject project = TestProject.Create("backend"))
            {
                project.CreateOutputFile(TestProject.Debug, "server.exe");
                var output = new RecordingOutput();

                BuildArtifactResolutionResult result = await ResolveAsync(
                    new OutputNameCaptureResult { Success = false, Message = "The output name capturer exited with code 1." },
                    project.ResolutionRequest(TestProject.Debug, "zig.exe"),
                    output);

                Assert.IsFalse(result.Success);
                TestAssert.Contains(output.Text, "Output name capturer failed");
                TestAssert.Contains(output.Text, "The output name capturer exited with code 1.");
            }
        }
    }
}
