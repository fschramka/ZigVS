const std = @import("std");

pub fn build(b: *std.Build) void {
    const target = b.standardTargetOptions(.{});
    const optimize = b.standardOptimizeOption(.{});
    const exe = b.addExecutable(.{
        .name = "greeter",
        .root_module = b.createModule(.{
            .root_source_file = b.path("src/main.zig"),
            .target = target,
            .optimize = optimize,
        }),
    });

    // clap is a lazy dependency: zig downloads it only when build() asks for it. Until it is in the
    // global cache, lazyDependency returns null and nothing is installed; the build runner then
    // reports the missing package, zig fetches it and runs build() again.
    if (b.lazyDependency("clap", .{ .target = target, .optimize = optimize })) |clap| {
        exe.root_module.addImport("clap", clap.module("clap"));
        b.installArtifact(exe);

        const run_step = b.step("run", "Run the greeter");
        const run_cmd = b.addRunArtifact(exe);
        run_cmd.step.dependOn(b.getInstallStep());
        if (b.args) |args| run_cmd.addArgs(args);
        run_step.dependOn(&run_cmd.step);
    }
}
