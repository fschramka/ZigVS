namespace ZigVS.Tests.Build
{
    using Microsoft.VisualStudio.TestTools.UnitTesting;
    using ZigVS.CoreCompatibility.Build;

    [TestClass]
    public sealed class FolderModeDirectoriesTests
    {
        const string ProjectDirectory = @"C:\Dev\Game";

        [TestMethod]
        public void DefaultName_IsZigCacheInTheProjectFolderWithoutConfigurationFolder()
        {
            Assert.AreEqual(
                @"C:\Dev\Game\.zig-cache",
                FolderModeDirectories.Intermediate(ProjectDirectory, FolderModeDirectories.DefaultIntermediateDirectoryName));
        }

        [DataTestMethod]
        [DataRow("cache", @"C:\Dev\Game\cache")]
        [DataRow(" cache ", @"C:\Dev\Game\cache")]
        [DataRow(@"build\cache", @"C:\Dev\Game\build\cache")]
        [DataRow(@"D:\ZigCache\Game", @"D:\ZigCache\Game")]
        public void OtherName_IsUsed(string directoryName, string expected)
        {
            Assert.AreEqual(expected, FolderModeDirectories.Intermediate(ProjectDirectory, directoryName));
        }

        [DataTestMethod]
        [DataRow(null)]
        [DataRow("")]
        [DataRow("   ")]
        [DataRow(".")]
        [DataRow("..")]
        [DataRow(@"..\..")]
        [DataRow(@"..\Game")]
        [DataRow(@"C:\Dev")]
        [DataRow(@"C:\")]
        [DataRow(@"c:\dev\game\")]
        public void NameThatIsEmptyOrNamesTheProjectFolderOrAParentOfIt_DefaultIsUsed(string? directoryName)
        {
            Assert.AreEqual(@"C:\Dev\Game\.zig-cache", FolderModeDirectories.Intermediate(ProjectDirectory, directoryName));
        }
    }
}
