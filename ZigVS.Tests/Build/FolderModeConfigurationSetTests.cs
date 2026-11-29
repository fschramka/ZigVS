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
        static readonly FolderModeConfigurationSet Defaults = FolderModeConfigurationSet.FromLists("debug fast", "x86_64-windows x86_64-linux");

        [TestMethod]
        public void FolderWithoutSavedConfigurations_UsesTheDefaults()
        {
            using (TestProject project = TestProject.Create())
            {
                FolderModeConfigurationSet loaded = FolderModeConfigurationSet.Load(FolderModeConfigurationSet.FilePath(project.Directory), Defaults);

                CollectionAssert.AreEqual(new[] { "debug", "fast" }, loaded.Configurations.ToArray());
                CollectionAssert.AreEqual(new[] { "x86_64-windows", "x86_64-linux" }, loaded.Platforms.ToArray());
                Assert.AreEqual("debug", loaded.ActiveConfiguration);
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
                    new[] { "small", "debug" },
                    new[] { "aarch64-linux-musl", "wasm32-wasi" },
                    "small",
                    "wasm32-wasi").Save(filePath);

                FolderModeConfigurationSet loaded = FolderModeConfigurationSet.Load(filePath, Defaults);

                CollectionAssert.AreEqual(new[] { "debug", "small" }, loaded.Configurations.ToArray());
                CollectionAssert.AreEqual(new[] { "aarch64-linux-musl", "wasm32-wasi" }, loaded.Platforms.ToArray());
                Assert.AreEqual("small", loaded.ActiveConfiguration);
                Assert.AreEqual("wasm32-wasi", loaded.ActivePlatform);
                Assert.AreEqual(new FolderModeConfiguration("wasm32-wasi", "small"), loaded.Active);
            }
        }

        [TestMethod]
        public void UnknownOptimizeModesAndInvalidPlatforms_AreDropped()
        {
            var set = new FolderModeConfigurationSet(
                new[] { "release", "fastest", "DEBUG", "debug" },
                new[] { "x86_64-windows", "", "x86_64 windows", "x86_64-windows", "x86_64-windows|debug", "native" },
                null,
                null);

            CollectionAssert.AreEqual(new[] { "debug" }, set.Configurations.ToArray());
            CollectionAssert.AreEqual(new[] { "x86_64-windows", "native" }, set.Platforms.ToArray());
        }

        [TestMethod]
        public void ActivePlatformThatIsNotInTheList_FallsBackToTheFirstPlatform()
        {
            var set = new FolderModeConfigurationSet(new[] { "debug" }, new[] { "x86_64-linux", "aarch64-linux" }, null, "x86_64-windows");

            Assert.AreEqual("x86_64-linux", set.ActivePlatform);
            Assert.AreEqual("aarch64-linux", set.WithActivePlatform("aarch64-linux").ActivePlatform);
        }

        [TestMethod]
        public void ActiveConfigurationThatIsNotInTheList_FallsBackToTheFirstConfiguration()
        {
            var set = new FolderModeConfigurationSet(new[] { "debug", "safe" }, new[] { "aarch64-windows" }, "small", null);

            Assert.AreEqual("debug", set.ActiveConfiguration);
            Assert.AreEqual("safe", set.WithActiveConfiguration("SAFE").ActiveConfiguration);
            Assert.AreEqual("debug", set.WithActiveConfiguration("fast").ActiveConfiguration);
        }

        [TestMethod]
        public void ChangingTheActiveConfiguration_KeepsTheActivePlatform()
        {
            var set = new FolderModeConfigurationSet(new[] { "debug", "safe" }, new[] { "x86_64-linux", "aarch64-windows" }, null, "aarch64-windows");

            Assert.AreEqual(new FolderModeConfiguration("aarch64-windows", "safe"), set.WithActiveConfiguration("safe").Active);
            Assert.AreEqual(new FolderModeConfiguration("x86_64-linux", "debug"), set.WithActivePlatform("x86_64-linux").Active);
        }

        [TestMethod]
        public void SavedFileWithoutPlatforms_KeepsSavedConfigurationsAndUsesDefaultPlatforms()
        {
            using (TestProject project = TestProject.Create())
            {
                string filePath = FolderModeConfigurationSet.FilePath(project.Directory);
                Directory.CreateDirectory(Path.GetDirectoryName(filePath));
                File.WriteAllText(filePath, "<ZigVSConfigurations><Configuration>safe</Configuration></ZigVSConfigurations>");

                FolderModeConfigurationSet loaded = FolderModeConfigurationSet.Load(filePath, Defaults);

                CollectionAssert.AreEqual(new[] { "safe" }, loaded.Configurations.ToArray());
                CollectionAssert.AreEqual(new[] { "x86_64-windows", "x86_64-linux" }, loaded.Platforms.ToArray());
            }
        }

        [TestMethod]
        public void FileSavedWithFormerOptimizeNames_IsLoadedWithTheNewNames()
        {
            using (TestProject project = TestProject.Create())
            {
                string filePath = FolderModeConfigurationSet.FilePath(project.Directory);
                Directory.CreateDirectory(Path.GetDirectoryName(filePath));
                File.WriteAllText(
                    filePath,
                    "<ZigVSConfigurations><ActiveConfiguration>ReleaseFast</ActiveConfiguration>" +
                    "<Configuration>Debug</Configuration><Configuration>ReleaseSafe</Configuration>" +
                    "<Configuration>ReleaseFast</Configuration><Configuration>ReleaseSmall</Configuration></ZigVSConfigurations>");

                FolderModeConfigurationSet loaded = FolderModeConfigurationSet.Load(filePath, Defaults);

                CollectionAssert.AreEqual(new[] { "debug", "safe", "fast", "small" }, loaded.Configurations.ToArray());
                Assert.AreEqual("fast", loaded.ActiveConfiguration);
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
