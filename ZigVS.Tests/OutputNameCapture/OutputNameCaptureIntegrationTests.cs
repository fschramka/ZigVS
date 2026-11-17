namespace ZigVS.Tests.OutputNameCapture
{
    using System;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.VisualStudio.TestTools.UnitTesting;
    using ZigVS.CoreCompatibility;
    using ZigVS.CoreCompatibility.Build;
    using ZigVS.CoreCompatibility.Processes;
    using ZigVS.Tests.Infrastructure;

    [TestClass]
    [TestCategory("Integration")]
    public sealed class OutputNameCaptureIntegrationTests
    {
        static readonly TimeSpan s_Limit = TimeSpan.FromMinutes(3);

        static Task<BuildArtifactResolutionResult> ResolveAsync(IBuildArtifactResolver resolver, BuildArtifactResolutionRequest request) =>
            TestAssert.CompletesWithinAsync(s_Limit, () => resolver.ResolveAsync(request, CancellationToken.None), "output name capture");

        static IBuildArtifactResolver CreateResolver(RecordingOutput output) =>
            new FolderModeBuildArtifactResolver(new OutputNameCapturer(new ProcessRunner(), output), output);

        static (TestProject Project, string Exe) SingleExeProject(string buildZig, FolderModeConfiguration configuration, string installedFileName, string projectFolder = "project")
        {
            TestProject project = TestProject.Create(projectFolder);
            project.WriteBuildZig(buildZig);
            project.CreateIntermediateDirectory(configuration);
            string exe = project.CreateOutputFile(configuration, installedFileName);
            return (project, exe);
        }

        static async Task AssertResolvesAsync(TestProject project, FolderModeConfiguration configuration, string expectedExe, string debugArtifactName = "")
        {
            var output = new RecordingOutput();
            BuildArtifactResolutionRequest request = project.ResolutionRequest(configuration, Zig.ExePath);
            request.DebugArtifactName = debugArtifactName;
            BuildArtifactResolutionResult result = await ResolveAsync(CreateResolver(output), request);
            TestAssert.ResolvedByCapturer(result, expectedExe, output);
        }

        [TestMethod]
        public async Task ZigInitTemplate_ExeIsFoundAsync()
        {
            (TestProject project, string exe) = SingleExeProject(BuildZig.ZigInitTemplate("game"), TestProject.Debug, "game.exe");
            using (project)
            {
                project.WriteFile("src/root.zig", BuildZig.RootZig);
                await AssertResolvesAsync(project, TestProject.Debug, exe);
            }
        }

        [TestMethod]
        public async Task SingleExe_ExeIsFoundAsync()
        {
            (TestProject project, string exe) = SingleExeProject(BuildZig.SingleExe("game"), TestProject.Debug, "game.exe");
            using (project)
            {
                await AssertResolvesAsync(project, TestProject.Debug, exe);
            }
        }

        [TestMethod]
        public async Task RelativeImportInBuildZig_ExeIsFoundAsync()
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
                await AssertResolvesAsync(project, TestProject.Debug, exe);
            }
        }

        [TestMethod]
        public async Task BuildZigUsesZonDependency_ExeIsFoundAsync()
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
                await AssertResolvesAsync(project, TestProject.Debug, exe);
            }
        }

        [TestMethod]
        public async Task BuildZigReadsFileNextToIt_ExeIsFoundAsync()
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
                await AssertResolvesAsync(project, TestProject.Debug, exe);
            }
        }

        [TestMethod]
        public async Task BuildZigReadsInstallDirectories_ExeIsFoundAsync()
        {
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
                await AssertResolvesAsync(project, TestProject.Debug, exe);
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
        public async Task OptimizeModeOfConfigurationIsPassed_ExeIsFoundAsync()
        {
            (TestProject project, string exe) = SingleExeProject(ExeNameDependsOnOptimize, TestProject.ReleaseFast, "game.exe");
            using (project)
            {
                await AssertResolvesAsync(project, TestProject.ReleaseFast, exe);
            }
        }

        [TestMethod]
        public async Task TargetOfConfigurationIsPassed_LinuxExeWithoutExtensionIsFoundAsync()
        {
            (TestProject project, string exe) = SingleExeProject(BuildZig.SingleExe("game"), TestProject.LinuxDebug, "game");
            using (project)
            {
                await AssertResolvesAsync(project, TestProject.LinuxDebug, exe);
            }
        }

        [TestMethod]
        public async Task BuildFunctionReturnsErrorUnion_ExeIsFoundAsync()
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
                await AssertResolvesAsync(project, TestProject.Debug, exe);
            }
        }

        [TestMethod]
        public async Task ExeInstalledToCustomDirectory_ExeIsFoundAsync()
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
                await AssertResolvesAsync(project, TestProject.Debug, exe);
            }
        }

        [TestMethod]
        public async Task BuildZigRunsZigAtConfigureTime_ExeIsFoundAsync()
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
                await AssertResolvesAsync(project, TestProject.Debug, exe);
            }
        }

        [TestMethod]
        public async Task BuildZigDeclaresNamesTheCapturerUses_ExeIsFoundAsync()
        {
            string buildZig = BuildZig.SingleExe("game") + """

                fn graph(b: *std.Build) void {
                    _ = b;
                }

                """;
            (TestProject project, string exe) = SingleExeProject(buildZig, TestProject.Debug, "game.exe");
            using (project)
            {
                await AssertResolvesAsync(project, TestProject.Debug, exe);
            }
        }

        [TestMethod]
        public async Task ProjectPathWithSpaces_ExeIsFoundAsync()
        {
            (TestProject project, string exe) = SingleExeProject(BuildZig.SingleExe("game"), TestProject.Debug, "game.exe", @"My Projects\Game Project");
            using (project)
            {
                await AssertResolvesAsync(project, TestProject.Debug, exe);
            }
        }

        [TestMethod]
        public async Task BuildZigEditedBetweenTwoF5_NewExeIsFoundAsync()
        {
            var (project, _) = SingleExeProject(BuildZig.SingleExe("game"), TestProject.Debug, "game.exe");
            using (project)
            {
                string client = project.CreateOutputFile(TestProject.Debug, "client.exe");
                var output = new RecordingOutput();
                IBuildArtifactResolver resolver = CreateResolver(output);

                await ResolveAsync(resolver, project.ResolutionRequest(TestProject.Debug, Zig.ExePath));
                project.WriteBuildZig(BuildZig.SingleExe("client"));
                BuildArtifactResolutionResult second = await ResolveAsync(resolver, project.ResolutionRequest(TestProject.Debug, Zig.ExePath));

                TestAssert.ResolvedByCapturer(second, client, output);
            }
        }

        [TestMethod]
        public async Task ConfigurationSwitchedBetweenTwoF5_ExeOfNewConfigurationIsFoundAsync()
        {
            (TestProject project, string debugExe) = SingleExeProject(ExeNameDependsOnOptimize, TestProject.Debug, "game-debug.exe");
            using (project)
            {
                project.CreateIntermediateDirectory(TestProject.ReleaseFast);
                string releaseExe = project.CreateOutputFile(TestProject.ReleaseFast, "game.exe");
                var output = new RecordingOutput();
                IBuildArtifactResolver resolver = CreateResolver(output);

                BuildArtifactResolutionResult debug = await ResolveAsync(resolver, project.ResolutionRequest(TestProject.Debug, Zig.ExePath));
                BuildArtifactResolutionResult release = await ResolveAsync(resolver, project.ResolutionRequest(TestProject.ReleaseFast, Zig.ExePath));

                TestAssert.ResolvedByCapturer(debug, debugExe, output);
                TestAssert.ResolvedByCapturer(release, releaseExe, output);
            }
        }

        [TestMethod]
        public async Task IntermediateDirectoryDoesNotExistYet_ExeIsFoundAsync()
        {
            using (TestProject project = TestProject.Create())
            {
                project.WriteBuildZig(BuildZig.SingleExe("game"));
                string exe = project.CreateOutputFile(TestProject.Debug, "game.exe");
                Assert.IsFalse(Directory.Exists(project.IntermediateDirectory(TestProject.Debug)), "precondition");

                await AssertResolvesAsync(project, TestProject.Debug, exe);
            }
        }

        [TestMethod]
        public async Task BuildZigPrintsToStdout_ExeIsFoundAsync()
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
                await AssertResolvesAsync(project, TestProject.Debug, exe);
            }
        }

        const string GameAndLevelEditor = """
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

        [TestMethod]
        public async Task SeveralExes_ExeBehindRunStepIsFoundAsync()
        {
            var (project, _) = SingleExeProject(GameAndLevelEditor, TestProject.Debug, "game.exe");
            using (project)
            {
                string editor = project.CreateOutputFile(TestProject.Debug, "level-editor.exe");
                await AssertResolvesAsync(project, TestProject.Debug, editor);
            }
        }

        [TestMethod]
        public async Task SeveralExes_DebugArtifactOptionNamesOne_ThatExeIsFoundAsync()
        {
            var (project, game) = SingleExeProject(GameAndLevelEditor, TestProject.Debug, "game.exe");
            using (project)
            {
                project.CreateOutputFile(TestProject.Debug, "level-editor.exe");
                await AssertResolvesAsync(project, TestProject.Debug, game, debugArtifactName: "game");
            }
        }

        [TestMethod]
        public async Task SeveralExes_DebugArtifactOptionNamesUnknownArtifact_ExeBehindRunStepIsFoundAsync()
        {
            var (project, _) = SingleExeProject(GameAndLevelEditor, TestProject.Debug, "game.exe");
            using (project)
            {
                string editor = project.CreateOutputFile(TestProject.Debug, "level-editor.exe");
                await AssertResolvesAsync(project, TestProject.Debug, editor, debugArtifactName: "server");
            }
        }
    }
}
