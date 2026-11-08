namespace ZigVS.Tests.Build
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Microsoft.VisualStudio.TestTools.UnitTesting;
    using ZigVS.CoreCompatibility;
    using ZigVS.CoreCompatibility.Build;

    [TestClass]
    public sealed class ZigDiagnosticPathsTests
    {
        const string SolutionDirectory = @"C:\Dev\Solution";

        static ZigDiagnostic Parse(string line) => ZigDiagnosticParser.Parse(line, SolutionDirectory)!;

        static ZigDiagnostic ResolveSingle(ZigDiagnostic diagnostic, IReadOnlyList<string> commandDirectories, params string[] existingFiles)
        {
            var existing = new HashSet<string>(existingFiles, StringComparer.OrdinalIgnoreCase);
            return ZigDiagnosticPaths.Resolve(new[] { diagnostic }, SolutionDirectory, commandDirectories, existing.Contains).Single();
        }

        [TestMethod]
        public void RelativeErrorFromSubBuild_IsResolvedAgainstTheSubBuildFolder()
        {
            ZigDiagnostic diagnostic = ResolveSingle(
                Parse(@"src\main.zig:65:18: error: expected ';' after statement"),
                new[] { @"C:\Dev\Solution\app" },
                @"C:\Dev\Solution\app\src\main.zig");

            Assert.AreEqual(@"C:\Dev\Solution\app\src\main.zig", diagnostic.File);
            Assert.AreEqual(65, diagnostic.Line);
            Assert.AreEqual(18, diagnostic.Column);
            Assert.AreEqual("expected ';' after statement", diagnostic.Message);
        }

        [TestMethod]
        public void RelativeSubBuildFolder_IsRelativeToTheWorkingDirectory()
        {
            ZigDiagnostic diagnostic = ResolveSingle(
                Parse(@"src\main.zig:1:1: error: x"),
                new[] { "app" },
                @"C:\Dev\Solution\app\src\main.zig");

            Assert.AreEqual(@"C:\Dev\Solution\app\src\main.zig", diagnostic.File);
        }

        [TestMethod]
        public void FileOnlyInTheWorkingDirectory_IsResolvedAgainstTheWorkingDirectory()
        {
            ZigDiagnostic diagnostic = ResolveSingle(
                Parse(@"build.zig:3:1: error: x"),
                new[] { @"C:\Dev\Solution\app" },
                @"C:\Dev\Solution\build.zig");

            Assert.AreEqual(@"C:\Dev\Solution\build.zig", diagnostic.File);
        }

        [TestMethod]
        public void FileInSecondSubBuildFolder_IsFound()
        {
            ZigDiagnostic diagnostic = ResolveSingle(
                Parse(@"src\lib.zig:1:1: error: x"),
                new[] { @"C:\Dev\Solution\app", @"C:\Dev\Solution\lib" },
                @"C:\Dev\Solution\lib\src\lib.zig");

            Assert.AreEqual(@"C:\Dev\Solution\lib\src\lib.zig", diagnostic.File);
        }

        [TestMethod]
        public void FileFoundNowhere_StaysInTheWorkingDirectory()
        {
            ZigDiagnostic diagnostic = ResolveSingle(
                Parse(@"src\main.zig:1:1: error: x"),
                new[] { @"C:\Dev\Solution\app" });

            Assert.AreEqual(@"C:\Dev\Solution\src\main.zig", diagnostic.File);
        }

        [TestMethod]
        public void AbsolutePath_IsNotChanged()
        {
            ZigDiagnostic diagnostic = ResolveSingle(
                Parse(@"D:\Other\src\main.zig:1:1: error: x"),
                new[] { @"C:\Dev\Solution\app" });

            Assert.AreEqual(@"D:\Other\src\main.zig", diagnostic.File);
        }

        [TestMethod]
        public void ErrorWithoutLocation_IsNotChanged()
        {
            ZigDiagnostic diagnostic = ResolveSingle(
                Parse("error: lld-link: undefined symbol: opus_encode"),
                new[] { @"C:\Dev\Solution\app" });

            Assert.AreEqual("", diagnostic.File);
            Assert.AreEqual("lld-link: undefined symbol: opus_encode", diagnostic.Message);
        }
    }
}
