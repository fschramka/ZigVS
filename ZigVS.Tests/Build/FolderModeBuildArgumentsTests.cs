namespace ZigVS.Tests.Build
{
    using System;
    using Microsoft.VisualStudio.TestTools.UnitTesting;
    using ZigVS.CoreCompatibility.Build;
    using ZigVS.Tests.Infrastructure;

    /// <summary>The "zig build" arguments of Build (Ctrl+Shift+B), Clean and the output name capturer.</summary>
    [TestClass]
    public sealed class FolderModeBuildArgumentsTests
    {
        /// <summary>The value following <paramref name="option"/> as zig receives it.</summary>
        static string ValueOf(string[] arguments, string option)
        {
            int index = Array.IndexOf(arguments, option);
            Assert.IsTrue(index >= 0 && index + 1 < arguments.Length,
                $"{option} not found. Arguments zig receives: [{string.Join("] [", arguments)}]");
            return arguments[index + 1];
        }

        [TestMethod]
        public void Configuration_IsSplitIntoTargetOptimizeModeAndDirectoryName()
        {
            Assert.AreEqual("x86_64-windows", FolderModeBuildArguments.GetArchitecture("x86_64-windows|ReleaseFast"));
            Assert.AreEqual("ReleaseFast", FolderModeBuildArguments.GetMode("x86_64-windows|ReleaseFast"));
            Assert.AreEqual("x86_64-windows-ReleaseFast", FolderModeBuildArguments.ConvertConfigurationToDirectoryName("x86_64-windows|ReleaseFast"));
            Assert.AreEqual("", FolderModeBuildArguments.ConvertConfigurationToDirectoryName(null));
        }

        [TestMethod]
        public void Create_PassesStepTargetOptimizeModeAndDirectories()
        {
            string[] arguments = WindowsCommandLine.Split(FolderModeBuildArguments.Create(
                "x86_64-windows|ReleaseFast",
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

        /// <summary>
        /// Build (Ctrl+Shift+B), Clean and the output name capturer all use these arguments, so a path that
        /// zig receives in pieces breaks all three.
        /// </summary>
        [DataTestMethod]
        [DataRow(@"C:\Users\Max Muster\Projects\Game")]
        [DataRow(@"C:\Dev\R&D (2024) 100% done!\Game")]
        public void ProjectPathWithSpacesOrSpecialCharacters_DirectoriesArriveAsOneArgument(string projectDirectory)
        {
            string intermediate = projectDirectory + @"\.zig-cache\x86_64-windows-Debug";
            string output = projectDirectory + @"\zig-out\x86_64-windows-Debug";

            string[] arguments = WindowsCommandLine.Split(FolderModeBuildArguments.Create("x86_64-windows|Debug", intermediate, output));

            Assert.AreEqual(intermediate, ValueOf(arguments, "--cache-dir"));
            Assert.AreEqual(output, ValueOf(arguments, "--prefix-exe-dir"));
        }
    }
}
