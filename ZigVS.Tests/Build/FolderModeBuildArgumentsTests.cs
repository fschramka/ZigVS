namespace ZigVS.Tests.Build
{
    using System;
    using System.Linq;
    using Microsoft.VisualStudio.TestTools.UnitTesting;
    using ZigVS.CoreCompatibility.Build;
    using ZigVS.Tests.Infrastructure;

    [TestClass]
    public sealed class FolderModeBuildArgumentsTests
    {
        static string ValueOf(string[] arguments, string option)
        {
            int index = Array.IndexOf(arguments, option);
            Assert.IsTrue(index >= 0 && index + 1 < arguments.Length,
                $"{option} not found. Arguments zig receives: [{string.Join("] [", arguments)}]");
            return arguments[index + 1];
        }

        static readonly FolderModeConfiguration WindowsDebug = new FolderModeConfiguration("x86_64-windows", "Debug");
        static readonly FolderModeConfiguration WindowsReleaseFast = new FolderModeConfiguration("x86_64-windows", "ReleaseFast");

        [TestMethod]
        public void Configuration_KeepsPlatformAndOptimizeModeSeparate()
        {
            Assert.AreEqual("x86_64-windows", WindowsReleaseFast.Platform);
            Assert.AreEqual("ReleaseFast", WindowsReleaseFast.Optimize);
            Assert.AreEqual("x86_64-windows-ReleaseFast", WindowsReleaseFast.DirectoryName);
            Assert.AreEqual("ReleaseFast x86_64-windows", WindowsReleaseFast.ToString());
            Assert.AreEqual("", FolderModeConfiguration.Empty.DirectoryName);
        }

        [TestMethod]
        public void Create_PassesStepTargetOptimizeModeAndDirectories()
        {
            string[] arguments = WindowsCommandLine.Split(FolderModeBuildArguments.Create(
                WindowsReleaseFast,
                @"C:\Dev\Game\.zig-cache\x86_64-windows-ReleaseFast",
                @"C:\Dev\Game\zig-out\x86_64-windows-ReleaseFast",
                "install"));

            Assert.AreEqual("build", arguments[0]);
            CollectionAssert.Contains(arguments, "install");
            CollectionAssert.Contains(arguments, "-Dtarget=x86_64-windows");
            CollectionAssert.Contains(arguments, "-Doptimize=ReleaseFast");
            Assert.AreEqual(@"C:\Dev\Game\.zig-cache\x86_64-windows-ReleaseFast", ValueOf(arguments, "--cache-dir"));
            Assert.AreEqual(@"C:\Dev\Game\zig-out\x86_64-windows-ReleaseFast", ValueOf(arguments, "--prefix-exe-dir"));
        }

        [TestMethod]
        public void Create_WithoutVerbose_ZigGetsNoVerboseArgument()
        {
            string[] arguments = WindowsCommandLine.Split(FolderModeBuildArguments.Create(
                WindowsDebug, @"C:\Dev\Game\.zig-cache\x86_64-windows-Debug", @"C:\Dev\Game\zig-out\x86_64-windows-Debug"));

            CollectionAssert.DoesNotContain(arguments, "--verbose");
            Assert.AreEqual("build", arguments[0]);
            Assert.AreEqual("-Dtarget=x86_64-windows", arguments[1]);
        }

        [TestMethod]
        public void Create_WithVerbose_ZigGetsVerboseArgumentAfterTheStep()
        {
            string[] arguments = WindowsCommandLine.Split(FolderModeBuildArguments.Create(
                WindowsDebug, @"C:\Dev\Game\.zig-cache\x86_64-windows-Debug", @"C:\Dev\Game\zig-out\x86_64-windows-Debug", "install", verbose: true));

            CollectionAssert.AreEqual(new[] { "build", "install", "--verbose" }, arguments.Take(3).ToArray());
        }

        [DataTestMethod]
        [DataRow(@"C:\Users\Max Muster\Projects\Game")]
        [DataRow(@"C:\Dev\R&D (2024) 100% done!\Game")]
        public void ProjectPathWithSpacesOrSpecialCharacters_DirectoriesArriveAsOneArgument(string projectDirectory)
        {
            string intermediate = projectDirectory + @"\.zig-cache\x86_64-windows-Debug";
            string output = projectDirectory + @"\zig-out\x86_64-windows-Debug";

            string[] arguments = WindowsCommandLine.Split(FolderModeBuildArguments.Create(WindowsDebug, intermediate, output));

            Assert.AreEqual(intermediate, ValueOf(arguments, "--cache-dir"));
            Assert.AreEqual(output, ValueOf(arguments, "--prefix-exe-dir"));
        }
    }
}
