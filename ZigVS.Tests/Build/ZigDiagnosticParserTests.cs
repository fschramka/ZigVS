namespace ZigVS.Tests.Build
{
    using Microsoft.VisualStudio.TestTools.UnitTesting;
    using ZigVS.CoreCompatibility;
    using ZigVS.CoreCompatibility.Build;

    [TestClass]
    public sealed class ZigDiagnosticParserTests
    {
        const string ProjectDirectory = @"C:\Dev\Game";

        static ZigDiagnostic Parse(string line)
        {
            ZigDiagnostic? diagnostic = ZigDiagnosticParser.Parse(line, ProjectDirectory);
            Assert.IsNotNull(diagnostic, "Not recognized: " + line);
            return diagnostic!;
        }

        [TestMethod]
        public void ErrorWithAbsoluteWindowsPath_FileLineColumnAndMessage()
        {
            ZigDiagnostic diagnostic = Parse(@"D:\Repos\okeanos\app\src\main.zig:12:5: error: use of undeclared identifier 'foo'");

            Assert.AreEqual(ZigDiagnosticSeverity.Error, diagnostic.Severity);
            Assert.AreEqual(@"D:\Repos\okeanos\app\src\main.zig", diagnostic.File);
            Assert.AreEqual(12, diagnostic.Line);
            Assert.AreEqual(5, diagnostic.Column);
            Assert.AreEqual("use of undeclared identifier 'foo'", diagnostic.Message);
        }

        [TestMethod]
        public void ErrorWithRelativePath_FileIsInTheProjectFolder()
        {
            ZigDiagnostic diagnostic = Parse(@"src\main.zig:2:5: error: expected ';' after statement");

            Assert.AreEqual(@"C:\Dev\Game\src\main.zig", diagnostic.File);
            Assert.AreEqual(2, diagnostic.Line);
        }

        [TestMethod]
        public void Warning_IsAWarning()
        {
            ZigDiagnostic diagnostic = Parse(@"C:\Dev\Game\lib\c\x.c:7:1: warning: unused variable 'y'");

            Assert.AreEqual(ZigDiagnosticSeverity.Warning, diagnostic.Severity);
            Assert.AreEqual("unused variable 'y'", diagnostic.Message);
        }

        [TestMethod]
        public void RepeatedError_KeepsTheTimesSuffixInTheMessage()
        {
            ZigDiagnostic diagnostic = Parse(@"C:\Dev\Game\src\main.zig:3:9: error: unused local constant (2 times)");

            Assert.AreEqual("unused local constant (2 times)", diagnostic.Message);
        }

        [TestMethod]
        public void ErrorWithoutLocation_HasMessageButNoFile()
        {
            ZigDiagnostic diagnostic = Parse("error: lld-link: undefined symbol: opus_encode");

            Assert.AreEqual(ZigDiagnosticSeverity.Error, diagnostic.Severity);
            Assert.AreEqual("", diagnostic.File);
            Assert.AreEqual(0, diagnostic.Line);
            Assert.AreEqual("lld-link: undefined symbol: opus_encode", diagnostic.Message);
        }

        [DataTestMethod]
        [DataRow(@"    C:\Dev\Game\src\main.zig:1:1: note: struct declared here")]
        [DataRow(@"C:\Dev\Game\src\main.zig:1:1: note: struct declared here")]
        [DataRow("    zigvs_undeclared_identifier();")]
        [DataRow("    ^~~~~~~~~~~~~~~~~~~~~~~~~~~")]
        [DataRow("install")]
        [DataRow(@"└─ install game")]
        [DataRow("")]
        [DataRow("error: the following build command failed with exit code 1:")]
        [DataRow("error: the following build command failed with exit code 255:")]
        [DataRow("error: 1 compilation errors")]
        [DataRow("error: 12 compilation errors")]
        public void OtherLines_AreNotDiagnostics(string line)
        {
            Assert.IsNull(ZigDiagnosticParser.Parse(line, ProjectDirectory));
        }
    }
}
