namespace ZigVS.Tests.Build
{
    using System.IO;
    using System.Linq;
    using Microsoft.VisualStudio.TestTools.UnitTesting;
    using ZigVS.CoreCompatibility.Build;
    using ZigVS.Tests.Infrastructure;

    [TestClass]
    public sealed class FolderModeConfigurationSetTests
    {
        static readonly FolderModeConfigurationSet Defaults = FolderModeConfigurationSet.FromLists("Debug ReleaseFast", "x86_64-windows x86_64-linux");

        [TestMethod]
        public void FolderWithoutSavedConfigurations_UsesTheDefaults()
        {
            using (TestProject project = TestProject.Create())
            {
                FolderModeConfigurationSet loaded = FolderModeConfigurationSet.Load(FolderModeConfigurationSet.FilePath(project.Directory), Defaults);

                CollectionAssert.AreEqual(new[] { "Debug", "ReleaseFast" }, loaded.Configurations.ToArray());
                CollectionAssert.AreEqual(new[] { "x86_64-windows", "x86_64-linux" }, loaded.Platforms.ToArray());
                Assert.AreEqual("Debug", loaded.ActiveConfiguration);
                Assert.AreEqual("x86_64-windows", loaded.ActivePlatform);
            }
        }

        [TestMethod]
        public void SavedConfigurations_AreLoadedBackUnchanged()
        {
            using (TestProject project = TestProject.Create())
            {
                string filePath = FolderModeConfigurationSet.FilePath(project.Directory);
                new FolderModeConfigurationSet(
                    new[] { "ReleaseSmall", "Debug" },
                    new[] { "aarch64-linux-musl", "wasm32-wasi" },
                    "ReleaseSmall",
                    "wasm32-wasi").Save(filePath);

                FolderModeConfigurationSet loaded = FolderModeConfigurationSet.Load(filePath, Defaults);

                CollectionAssert.AreEqual(new[] { "Debug", "ReleaseSmall" }, loaded.Configurations.ToArray());
                CollectionAssert.AreEqual(new[] { "aarch64-linux-musl", "wasm32-wasi" }, loaded.Platforms.ToArray());
                Assert.AreEqual("ReleaseSmall", loaded.ActiveConfiguration);
                Assert.AreEqual("wasm32-wasi", loaded.ActivePlatform);
                Assert.AreEqual(new FolderModeConfiguration("wasm32-wasi", "ReleaseSmall"), loaded.Active);
            }
        }

        [TestMethod]
        public void UnknownOptimizeModesAndInvalidPlatforms_AreDropped()
        {
            var set = new FolderModeConfigurationSet(
                new[] { "release", "Fastest", "debug", "Debug" },
                new[] { "x86_64-windows", "", "x86_64 windows", "x86_64-windows", "x86_64-windows|Debug", "native" },
                null,
                null);

            CollectionAssert.AreEqual(new[] { "Debug" }, set.Configurations.ToArray());
            CollectionAssert.AreEqual(new[] { "x86_64-windows", "native" }, set.Platforms.ToArray());
        }

        [TestMethod]
        public void ActivePlatformThatIsNotInTheList_FallsBackToTheFirstPlatform()
        {
            var set = new FolderModeConfigurationSet(new[] { "Debug" }, new[] { "x86_64-linux", "aarch64-linux" }, null, "x86_64-windows");

            Assert.AreEqual("x86_64-linux", set.ActivePlatform);
            Assert.AreEqual("aarch64-linux", set.WithActivePlatform("aarch64-linux").ActivePlatform);
        }

        [TestMethod]
        public void ActiveConfigurationThatIsNotInTheList_FallsBackToTheFirstConfiguration()
        {
            var set = new FolderModeConfigurationSet(new[] { "Debug", "ReleaseSafe" }, new[] { "aarch64-windows" }, "ReleaseSmall", null);

            Assert.AreEqual("Debug", set.ActiveConfiguration);
            Assert.AreEqual("ReleaseSafe", set.WithActiveConfiguration("releasesafe").ActiveConfiguration);
            Assert.AreEqual("Debug", set.WithActiveConfiguration("ReleaseFast").ActiveConfiguration);
        }

        [TestMethod]
        public void ChangingTheActiveConfiguration_KeepsTheActivePlatform()
        {
            var set = new FolderModeConfigurationSet(new[] { "Debug", "ReleaseSafe" }, new[] { "x86_64-linux", "aarch64-windows" }, null, "aarch64-windows");

            Assert.AreEqual(new FolderModeConfiguration("aarch64-windows", "ReleaseSafe"), set.WithActiveConfiguration("ReleaseSafe").Active);
            Assert.AreEqual(new FolderModeConfiguration("x86_64-linux", "Debug"), set.WithActivePlatform("x86_64-linux").Active);
        }

        [TestMethod]
        public void SavedFileWithoutPlatforms_KeepsSavedConfigurationsAndUsesDefaultPlatforms()
        {
            using (TestProject project = TestProject.Create())
            {
                string filePath = FolderModeConfigurationSet.FilePath(project.Directory);
                Directory.CreateDirectory(Path.GetDirectoryName(filePath));
                File.WriteAllText(filePath, "<ZigVSConfigurations><Configuration>ReleaseSafe</Configuration></ZigVSConfigurations>");

                FolderModeConfigurationSet loaded = FolderModeConfigurationSet.Load(filePath, Defaults);

                CollectionAssert.AreEqual(new[] { "ReleaseSafe" }, loaded.Configurations.ToArray());
                CollectionAssert.AreEqual(new[] { "x86_64-windows", "x86_64-linux" }, loaded.Platforms.ToArray());
            }
        }

        [TestMethod]
        public void CorruptFile_UsesTheDefaults()
        {
            using (TestProject project = TestProject.Create())
            {
                string filePath = FolderModeConfigurationSet.FilePath(project.Directory);
                Directory.CreateDirectory(Path.GetDirectoryName(filePath));
                File.WriteAllText(filePath, "<ZigVSConfigurations><Platform>");

                FolderModeConfigurationSet loaded = FolderModeConfigurationSet.Load(filePath, Defaults);

                Assert.AreSame(Defaults, loaded);
            }
        }
    }
}
