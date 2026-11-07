namespace ZigVS.Tests.OutputNameCapture
{
    using System;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using Microsoft.VisualStudio.TestTools.UnitTesting;
    using ZigVS.CoreCompatibility;
    using ZigVS.CoreCompatibility.Build;
    using ZigVS.CoreCompatibility.Processes;
    using ZigVS.Tests.Infrastructure;

    /// <summary>
    /// F5 on a fresh clone whose build.zig only installs the exe once a lazy dependency is downloaded
    /// (ZigProjects\LazyDependency: zig-clap 0.12.0 from GitHub). Needs zig.exe on PATH and internet access.
    /// </summary>
    [TestClass]
    [TestCategory("Integration")]
    [TestCategory("Network")]
    public sealed class LazyDependencyTests
    {
        const string ClapPackageHash = "clap-0.12.0-oBajB7foAQDqlSwaSG5g0yq7xGbQARUsBk5T64gAOqP5";

        [TestMethod]
        public void LazyDependencyNotDownloadedYet_IsFetchedAndExeIsFound()
        {
            using (TestProject project = TestProject.CreateFromTemplate("LazyDependency"))
            {
                string exe = project.CreateOutputFile(TestProject.Debug, "greeter.exe");

                // An empty global cache, so the package is really missing (zig keeps fetched packages in
                // the global cache). zig.exe started by the capturer inherits this variable.
                string globalCache = Path.GetFullPath(Path.Combine(project.Directory, "..", "zig-global-cache"));
                string? previousGlobalCache = Environment.GetEnvironmentVariable("ZIG_GLOBAL_CACHE_DIR");
                Environment.SetEnvironmentVariable("ZIG_GLOBAL_CACHE_DIR", globalCache);
                try
                {
                    var output = new RecordingOutput();
                    var capturer = new OutputNameCapturer(new ProcessRunner(), output);
                    OutputNameCaptureRequest request = project.CaptureRequest(TestProject.Debug, Zig.ExePath);
                    // An empty global cache means zig also compiles the build runner's std from scratch.
                    request.Timeout = TimeSpan.FromMinutes(5);

                    OutputNameCaptureResult result = TestAssert.CompletesWithin(
                        TimeSpan.FromMinutes(6), () => capturer.CaptureAsync(request, CancellationToken.None), "output name capture");

                    string details = $"{Environment.NewLine}Message: {result.Message}{Environment.NewLine}stderr:{Environment.NewLine}{result.StandardError}{Environment.NewLine}Output window:{Environment.NewLine}{output.Text}";
                    Assert.IsTrue(result.Success, "Capture failed." + details);
                    TestAssert.SamePath(exe, result.Value, details);

                    string packages = Path.Combine(globalCache, "p");
                    Assert.IsTrue(
                        Directory.Exists(packages) &&
                        Directory.EnumerateFileSystemEntries(packages).Any(p => Path.GetFileName(p).StartsWith(ClapPackageHash, StringComparison.Ordinal)),
                        "zig-clap was not downloaded into the empty global cache, so the lazy dependency was not exercised.");
                }
                finally
                {
                    Environment.SetEnvironmentVariable("ZIG_GLOBAL_CACHE_DIR", previousGlobalCache);
                }
            }
        }
    }
}
