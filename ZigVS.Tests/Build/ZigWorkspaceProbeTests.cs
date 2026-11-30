namespace ZigVS.Tests.Build
{
    using System.IO;
    using Microsoft.VisualStudio.TestTools.UnitTesting;
    using ZigVS.CoreCompatibility.Build;
    using ZigVS.Tests.Infrastructure;

    [TestClass]
    public sealed class ZigWorkspaceProbeTests
    {
        [TestMethod]
        public void BuildFileInTheFolderRoot_FolderIsAZigWorkspace()
        {
            using (TestProject project = TestProject.Create())
            {
                project.WriteFile("build.zig", "");

                Assert.IsTrue(ZigWorkspaceProbe.HasBuildFile(project.Directory));
            }
        }

        [TestMethod]
        public void BuildFileOneLevelBelowTheFolderRoot_FolderIsAZigWorkspace()
        {
            using (TestProject project = TestProject.Create())
            {
                project.WriteFile("game/build.zig", "");

                Assert.IsTrue(ZigWorkspaceProbe.HasBuildFile(project.Directory));
            }
        }

        [TestMethod]
        public void BuildFileTwoLevelsBelowTheFolderRoot_FolderIsNotAZigWorkspace()
        {
            using (TestProject project = TestProject.Create())
            {
                project.WriteFile("generator/templates/build.zig", "");

                Assert.IsFalse(ZigWorkspaceProbe.HasBuildFile(project.Directory));
            }
        }

        [TestMethod]
        public void ZigSourcesWithoutBuildFile_FolderIsNotAZigWorkspace()
        {
            using (TestProject project = TestProject.Create())
            {
                Assert.IsFalse(ZigWorkspaceProbe.HasBuildFile(project.Directory));
            }
        }

        [TestMethod]
        public void FolderNamedLikeTheBuildFile_FolderIsNotAZigWorkspace()
        {
            using (TestProject project = TestProject.Create())
            {
                Directory.CreateDirectory(Path.Combine(project.Directory, "build.zig"));

                Assert.IsFalse(ZigWorkspaceProbe.HasBuildFile(project.Directory));
            }
        }

        [DataTestMethod]
        [DataRow(null)]
        [DataRow("")]
        [DataRow("   ")]
        [DataRow(@"C:\ZigVS\FolderThatDoesNotExist")]
        public void MissingFolder_IsNotAZigWorkspace(string? folder)
        {
            Assert.IsFalse(ZigWorkspaceProbe.HasBuildFile(folder));
        }
    }
}
