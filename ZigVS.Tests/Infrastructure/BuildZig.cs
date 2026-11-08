namespace ZigVS.Tests.Infrastructure
{
    internal static class BuildZig
    {
        internal static string SingleExe(string exeName) => $$"""
            const std = @import("std");

            pub fn build(b: *std.Build) void {
                const target = b.standardTargetOptions(.{});
                const optimize = b.standardOptimizeOption(.{});
                const exe = b.addExecutable(.{
                    .name = "{{exeName}}",
                    .root_module = b.createModule(.{
                        .root_source_file = b.path("src/main.zig"),
                        .target = target,
                        .optimize = optimize,
                    }),
                });
                b.installArtifact(exe);
            }

            """;

        internal static string SubBuild(string folder) => $$"""
            const std = @import("std");

            pub fn build(b: *std.Build) void {
                _ = b.standardTargetOptions(.{});
                _ = b.standardOptimizeOption(.{});
                const sub_build = b.addSystemCommand(&.{ b.graph.zig_exe, "build" });
                sub_build.setCwd(b.path("{{folder}}"));
                b.getInstallStep().dependOn(&sub_build.step);
            }

            """;

        internal static string ZigInitTemplate(string name) => $$"""
            const std = @import("std");

            pub fn build(b: *std.Build) void {
                const target = b.standardTargetOptions(.{});
                const optimize = b.standardOptimizeOption(.{});
                const mod = b.addModule("{{name}}", .{
                    .root_source_file = b.path("src/root.zig"),
                    .target = target,
                });
                const exe = b.addExecutable(.{
                    .name = "{{name}}",
                    .root_module = b.createModule(.{
                        .root_source_file = b.path("src/main.zig"),
                        .target = target,
                        .optimize = optimize,
                        .imports = &.{
                            .{ .name = "{{name}}", .module = mod },
                        },
                    }),
                });
                b.installArtifact(exe);
                const run_step = b.step("run", "Run the app");
                const run_cmd = b.addRunArtifact(exe);
                run_step.dependOn(&run_cmd.step);
                run_cmd.step.dependOn(b.getInstallStep());
                if (b.args) |args| {
                    run_cmd.addArgs(args);
                }
                const mod_tests = b.addTest(.{
                    .root_module = mod,
                });
                const run_mod_tests = b.addRunArtifact(mod_tests);
                const exe_tests = b.addTest(.{
                    .root_module = exe.root_module,
                });
                const run_exe_tests = b.addRunArtifact(exe_tests);
                const test_step = b.step("test", "Run tests");
                test_step.dependOn(&run_mod_tests.step);
                test_step.dependOn(&run_exe_tests.step);
            }

            """;

        internal const string RootZig = """
            pub fn add(a: i32, b: i32) i32 {
                return a + b;
            }

            """;

        internal static string RootZon(string dependencies) => $$"""
            .{
                .name = .zigvs_fixture,
                .version = "0.0.1",
                .minimum_zig_version = "0.16.0",
                .fingerprint = 0x653dfd377a0d882e,
                .dependencies = .{
                    {{dependencies}}
                },
                .paths = .{""},
            }

            """;

        internal const string HelperZon = """
            .{
                .name = .zigvs_helper,
                .version = "0.0.1",
                .minimum_zig_version = "0.16.0",
                .fingerprint = 0xef04772f25ff8e2a,
                .paths = .{""},
            }

            """;

        internal const string HelperBuildZig = """
            const std = @import("std");

            pub fn build(b: *std.Build) void {
                _ = b.addModule("helper", .{
                    .root_source_file = b.path("helper.zig"),
                });
            }

            """;

        internal const string HelperZig = """
            pub fn answer() u32 {
                return 42;
            }

            """;
    }
}
