namespace ZigVS.Tests.OutputNameCapture
{
    using System;
    using System.IO;
    using System.Threading;
    using Microsoft.VisualStudio.TestTools.UnitTesting;
    using ZigVS.CoreCompatibility;
    using ZigVS.CoreCompatibility.Build;
    using ZigVS.CoreCompatibility.Processes;
    using ZigVS.Tests.Infrastructure;

    /// <summary>
    /// F5 in folder mode: which exe does ZigVS start? Each test writes a project, creates the exe(s) the
    /// real build would install (empty files; only their location matters), runs the real output name
    /// capturer with zig.exe from PATH and checks that the resolver picks the right file.
    /// </summary>
    [TestClass]
    [TestCategory("Integration")]
    public sealed class OutputNameCaptureIntegrationTests
    {
        static readonly TimeSpan s_Limit = TimeSpan.FromMinutes(3);

        static BuildArtifactResolutionResult Resolve(IBuildArtifactResolver resolver, BuildArtifactResolutionRequest request) =>
            TestAssert.CompletesWithin(s_Limit, () => resolver.ResolveAsync(request, CancellationToken.None), "output name capture");

        static IBuildArtifactResolver CreateResolver(RecordingOutput output) =>
            new FolderModeBuildArtifactResolver(new OutputNameCapturer(new ProcessRunner(), output), output);

        /// <summary>Project with build.zig, the configuration's .zig-cache folder (it was built before) and the installed exe.</summary>
        static (TestProject Project, string Exe) SingleExeProject(string buildZig, string configuration, string installedFileName, string projectFolder = "project")
        {
            TestProject project = TestProject.Create(projectFolder);
            project.WriteBuildZig(buildZig);
            project.CreateIntermediateDirectory(configuration);
            string exe = project.CreateOutputFile(configuration, installedFileName);
            return (project, exe);
        }

        static void AssertResolves(TestProject project, string configuration, string expectedExe)
        {
            var output = new RecordingOutput();
            BuildArtifactResolutionResult result = Resolve(CreateResolver(output), project.ResolutionRequest(configuration, Zig.ExePath));
            TestAssert.ResolvedByCapturer(result, expectedExe, output);
        }

        // ---------------------------------------------------------------------------------------------
        // Plain projects.

        [TestMethod]
        public void ZigInitTemplate_ExeIsFound()
        {
            (TestProject project, string exe) = SingleExeProject(BuildZig.ZigInitTemplate("game"), TestProject.Debug, "game.exe");
            using (project)
            {
                project.WriteFile("src/root.zig", BuildZig.RootZig);
                AssertResolves(project, TestProject.Debug, exe);
            }
        }

        [TestMethod]
        public void SingleExe_ExeIsFound()
        {
            (TestProject project, string exe) = SingleExeProject(BuildZig.SingleExe("game"), TestProject.Debug, "game.exe");
            using (project)
            {
                AssertResolves(project, TestProject.Debug, exe);
            }
        }

        // ---------------------------------------------------------------------------------------------
        // What build.zig does at configure time.

        [TestMethod]
        public void RelativeImportInBuildZig_ExeIsFound()
        {
            string buildZig = """
                const std = @import("std");
                const common = @import("build/common.zig");

                pub fn build(b: *std.Build) void {
                    const target = b.standardTargetOptions(.{});
                    const optimize = b.standardOptimizeOption(.{});
                    const exe = b.addExecutable(.{
                        .name = common.exe_name,
                        .root_module = b.createModule(.{
                            .root_source_file = b.path("src/main.zig"),
                            .target = target,
                            .optimize = optimize,
                        }),
                    });
                    b.installArtifact(exe);
                }

                """;
            (TestProject project, string exe) = SingleExeProject(buildZig, TestProject.Debug, "client.exe");
            using (project)
            {
                project.WriteFile("build/common.zig", "pub const exe_name = \"client\";\n");
                AssertResolves(project, TestProject.Debug, exe);
            }
        }

        [TestMethod]
        public void BuildZigUsesZonDependency_ExeIsFound()
        {
            string buildZig = """
                const std = @import("std");

                pub fn build(b: *std.Build) void {
                    const target = b.standardTargetOptions(.{});
                    const optimize = b.standardOptimizeOption(.{});
                    const helper = b.dependency("helper", .{});
                    const exe = b.addExecutable(.{
                        .name = "server",
                        .root_module = b.createModule(.{
                            .root_source_file = b.path("src/main.zig"),
                            .target = target,
                            .optimize = optimize,
                            .imports = &.{
                                .{ .name = "helper", .module = helper.module("helper") },
                            },
                        }),
                    });
                    b.installArtifact(exe);
                }

                """;
            (TestProject project, string exe) = SingleExeProject(buildZig, TestProject.Debug, "server.exe", "backend");
            using (project)
            {
                project.WriteFile("build.zig.zon", BuildZig.RootZon(".helper = .{ .path = \"helper\" },"));
                project.WriteFile("helper/build.zig", BuildZig.HelperBuildZig);
                project.WriteFile("helper/build.zig.zon", BuildZig.HelperZon);
                project.WriteFile("helper/helper.zig", BuildZig.HelperZig);
                AssertResolves(project, TestProject.Debug, exe);
            }
        }

        [TestMethod]
        public void BuildZigReadsFileNextToIt_ExeIsFound()
        {
            string buildZig = """
                const std = @import("std");

                pub fn build(b: *std.Build) void {
                    const target = b.standardTargetOptions(.{});
                    const optimize = b.standardOptimizeOption(.{});
                    const raw = b.build_root.handle.readFileAlloc(b.graph.io, "version.txt", b.allocator, .limited(64)) catch
                        @panic("version.txt not found next to build.zig");
                    const version = std.mem.trim(u8, raw, " \r\n");
                    const exe = b.addExecutable(.{
                        .name = b.fmt("game-{s}", .{version}),
                        .root_module = b.createModule(.{
                            .root_source_file = b.path("src/main.zig"),
                            .target = target,
                            .optimize = optimize,
                        }),
                    });
                    b.installArtifact(exe);
                }

                """;
            (TestProject project, string exe) = SingleExeProject(buildZig, TestProject.Debug, "game-1.4.exe");
            using (project)
            {
                project.WriteFile("version.txt", "1.4\n");
                AssertResolves(project, TestProject.Debug, exe);
            }
        }

        [TestMethod]
        public void BuildZigReadsInstallDirectories_ExeIsFound()
        {
            // Like streamSource/build.zig: build() compares b.exe_dir with the default exe dir.
            // ZigVS passes --prefix-exe-dir, so b.exe_dir is not the default and the exe is called "game".
            string buildZig = """
                const std = @import("std");

                pub fn build(b: *std.Build) void {
                    const target = b.standardTargetOptions(.{});
                    const optimize = b.standardOptimizeOption(.{});
                    const default_exe_dir = b.pathJoin(&.{ b.install_path, "bin" });
                    const name = if (std.mem.eql(u8, b.exe_dir, default_exe_dir)) "game-plain" else "game";
                    const exe = b.addExecutable(.{
                        .name = name,
                        .root_module = b.createModule(.{
                            .root_source_file = b.path("src/main.zig"),
                            .target = target,
                            .optimize = optimize,
                        }),
                    });
                    b.installArtifact(exe);
                }

                """;
            (TestProject project, string exe) = SingleExeProject(buildZig, TestProject.Debug, "game.exe");
            using (project)
            {
                AssertResolves(project, TestProject.Debug, exe);
            }
        }

        const string ExeNameDependsOnOptimize = """
            const std = @import("std");

            pub fn build(b: *std.Build) void {
                const target = b.standardTargetOptions(.{});
                const optimize = b.standardOptimizeOption(.{});
                const exe = b.addExecutable(.{
                    .name = if (optimize == .Debug) "game-debug" else "game",
                    .root_module = b.createModule(.{
                        .root_source_file = b.path("src/main.zig"),
                        .target = target,
                        .optimize = optimize,
                    }),
                });
                b.installArtifact(exe);
            }

            """;

        [TestMethod]
        public void OptimizeModeOfConfigurationIsPassed_ExeIsFound()
        {
            (TestProject project, string exe) = SingleExeProject(ExeNameDependsOnOptimize, TestProject.ReleaseFast, "game.exe");
            using (project)
            {
                AssertResolves(project, TestProject.ReleaseFast, exe);
            }
        }

        [TestMethod]
        public void TargetOfConfigurationIsPassed_LinuxExeWithoutExtensionIsFound()
        {
            (TestProject project, string exe) = SingleExeProject(BuildZig.SingleExe("game"), TestProject.LinuxDebug, "game");
            using (project)
            {
                AssertResolves(project, TestProject.LinuxDebug, exe);
            }
        }

        [TestMethod]
        public void BuildFunctionReturnsErrorUnion_ExeIsFound()
        {
            string buildZig = """
                const std = @import("std");

                pub fn build(b: *std.Build) !void {
                    const target = b.standardTargetOptions(.{});
                    const optimize = b.standardOptimizeOption(.{});
                    const name = try b.allocator.dupe(u8, "game");
                    const exe = b.addExecutable(.{
                        .name = name,
                        .root_module = b.createModule(.{
                            .root_source_file = b.path("src/main.zig"),
                            .target = target,
                            .optimize = optimize,
                        }),
                    });
                    b.installArtifact(exe);
                }

                """;
            (TestProject project, string exe) = SingleExeProject(buildZig, TestProject.Debug, "game.exe");
            using (project)
            {
                AssertResolves(project, TestProject.Debug, exe);
            }
        }

        [TestMethod]
        public void ExeInstalledToCustomDirectory_ExeIsFound()
        {
            string buildZig = """
                const std = @import("std");

                pub fn build(b: *std.Build) void {
                    const target = b.standardTargetOptions(.{});
                    const optimize = b.standardOptimizeOption(.{});
                    const exe = b.addExecutable(.{
                        .name = "converter",
                        .root_module = b.createModule(.{
                            .root_source_file = b.path("src/main.zig"),
                            .target = target,
                            .optimize = optimize,
                        }),
                    });
                    const install = b.addInstallArtifact(exe, .{ .dest_dir = .{ .override = .{ .custom = "tools" } } });
                    b.getInstallStep().dependOn(&install.step);
                }

                """;
            using (TestProject project = TestProject.Create())
            {
                project.WriteBuildZig(buildZig);
                project.CreateIntermediateDirectory(TestProject.Debug);
                string exe = project.CreateEmptyFile(Path.Combine(project.Directory, TestProject.OutputDirectoryName, "tools", "converter.exe"));
                AssertResolves(project, TestProject.Debug, exe);
            }
        }

        [TestMethod]
        public void BuildZigRunsZigAtConfigureTime_ExeIsFound()
        {
            string buildZig = """
                const std = @import("std");

                pub fn build(b: *std.Build) void {
                    const target = b.standardTargetOptions(.{});
                    const optimize = b.standardOptimizeOption(.{});
                    const version = b.run(&.{ b.graph.zig_exe, "version" });
                    const exe = b.addExecutable(.{
                        .name = b.fmt("game-{s}", .{std.mem.trim(u8, version, " \r\n")}),
                        .root_module = b.createModule(.{
                            .root_source_file = b.path("src/main.zig"),
                            .target = target,
                            .optimize = optimize,
                        }),
                    });
                    b.installArtifact(exe);
                }

                """;
            (TestProject project, string exe) = SingleExeProject(buildZig, TestProject.Debug, "game-" + Zig.Version + ".exe");
            using (project)
            {
                AssertResolves(project, TestProject.Debug, exe);
            }
        }

        [TestMethod]
        public void BuildZigDeclaresNamesTheCapturerUses_ExeIsFound()
        {
            string buildZig = BuildZig.SingleExe("game") + """

                /// Prints the step graph (debug helper).
                fn graph(b: *std.Build) void {
                    _ = b;
                }

                """;
            (TestProject project, string exe) = SingleExeProject(buildZig, TestProject.Debug, "game.exe");
            using (project)
            {
                AssertResolves(project, TestProject.Debug, exe);
            }
        }

        [TestMethod]
        public void ProjectPathWithSpaces_ExeIsFound()
        {
            (TestProject project, string exe) = SingleExeProject(BuildZig.SingleExe("game"), TestProject.Debug, "game.exe", @"My Projects\Game Project");
            using (project)
            {
                AssertResolves(project, TestProject.Debug, exe);
            }
        }

        // ---------------------------------------------------------------------------------------------
        // Repeated F5, new folders, noisy build.zig.

        [TestMethod]
        public void BuildZigEditedBetweenTwoF5_NewExeIsFound()
        {
            var (project, _) = SingleExeProject(BuildZig.SingleExe("game"), TestProject.Debug, "game.exe");
            using (project)
            {
                // zig build does not delete old outputs, so game.exe stays next to client.exe.
                string client = project.CreateOutputFile(TestProject.Debug, "client.exe");
                var output = new RecordingOutput();
                IBuildArtifactResolver resolver = CreateResolver(output);

                Resolve(resolver, project.ResolutionRequest(TestProject.Debug, Zig.ExePath));
                project.WriteBuildZig(BuildZig.SingleExe("client"));
                BuildArtifactResolutionResult second = Resolve(resolver, project.ResolutionRequest(TestProject.Debug, Zig.ExePath));

                TestAssert.ResolvedByCapturer(second, client, output);
            }
        }

        [TestMethod]
        public void ConfigurationSwitchedBetweenTwoF5_ExeOfNewConfigurationIsFound()
        {
            (TestProject project, string debugExe) = SingleExeProject(ExeNameDependsOnOptimize, TestProject.Debug, "game-debug.exe");
            using (project)
            {
                project.CreateIntermediateDirectory(TestProject.ReleaseFast);
                string releaseExe = project.CreateOutputFile(TestProject.ReleaseFast, "game.exe");
                var output = new RecordingOutput();
                IBuildArtifactResolver resolver = CreateResolver(output);

                BuildArtifactResolutionResult debug = Resolve(resolver, project.ResolutionRequest(TestProject.Debug, Zig.ExePath));
                BuildArtifactResolutionResult release = Resolve(resolver, project.ResolutionRequest(TestProject.ReleaseFast, Zig.ExePath));

                TestAssert.ResolvedByCapturer(debug, debugExe, output);
                TestAssert.ResolvedByCapturer(release, releaseExe, output);
            }
        }

        [TestMethod]
        public void IntermediateDirectoryDoesNotExistYet_ExeIsFound()
        {
            using (TestProject project = TestProject.Create())
            {
                project.WriteBuildZig(BuildZig.SingleExe("game"));
                string exe = project.CreateOutputFile(TestProject.Debug, "game.exe");
                Assert.IsFalse(Directory.Exists(project.IntermediateDirectory(TestProject.Debug)), "precondition");

                AssertResolves(project, TestProject.Debug, exe);
            }
        }

        [TestMethod]
        public void BuildZigPrintsToStdout_ExeIsFound()
        {
            string buildZig = """
                const std = @import("std");

                pub fn build(b: *std.Build) void {
                    const target = b.standardTargetOptions(.{});
                    const optimize = b.standardOptimizeOption(.{});
                    std.Io.File.stdout().writeStreamingAll(b.graph.io, "using vendored SDK\n") catch {};
                    const exe = b.addExecutable(.{
                        .name = "game",
                        .root_module = b.createModule(.{
                            .root_source_file = b.path("src/main.zig"),
                            .target = target,
                            .optimize = optimize,
                        }),
                    });
                    b.installArtifact(exe);
                }

                """;
            (TestProject project, string exe) = SingleExeProject(buildZig, TestProject.Debug, "game.exe");
            using (project)
            {
                AssertResolves(project, TestProject.Debug, exe);
            }
        }

        // ---------------------------------------------------------------------------------------------
        // Several executables.

        [TestMethod]
        public void SeveralExes_ExeBehindRunStepIsFound()
        {
            string buildZig = """
                const std = @import("std");

                pub fn build(b: *std.Build) void {
                    const target = b.standardTargetOptions(.{});
                    const optimize = b.standardOptimizeOption(.{});
                    const game = b.addExecutable(.{
                        .name = "game",
                        .root_module = b.createModule(.{
                            .root_source_file = b.path("src/main.zig"),
                            .target = target,
                            .optimize = optimize,
                        }),
                    });
                    b.installArtifact(game);
                    const editor = b.addExecutable(.{
                        .name = "level-editor",
                        .root_module = b.createModule(.{
                            .root_source_file = b.path("src/main.zig"),
                            .target = target,
                            .optimize = optimize,
                        }),
                    });
                    b.installArtifact(editor);
                    const run_step = b.step("run", "Run the level editor");
                    const run_cmd = b.addRunArtifact(editor);
                    run_step.dependOn(&run_cmd.step);
                }

                """;
            var (project, _) = SingleExeProject(buildZig, TestProject.Debug, "game.exe");
            using (project)
            {
                string editor = project.CreateOutputFile(TestProject.Debug, "level-editor.exe");
                AssertResolves(project, TestProject.Debug, editor);
            }
        }
    }
}
