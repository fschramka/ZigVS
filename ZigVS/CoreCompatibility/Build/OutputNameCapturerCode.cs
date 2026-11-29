namespace ZigVS.CoreCompatibility.Build
{
    internal static class OutputNameCapturerCode
    {
        internal const string TargetZigVersion = "0.17.1";

        internal const string Default =
@"const std = @import(""std"");
const Configuration = std.Build.Configuration;

pub fn main(init: std.process.Init) !void {
    const arena = init.arena.allocator();
    const io = init.io;

    const args = try init.minimal.args.toSlice(arena);
    if (args.len < 2) return error.MissingZigExePath;

    var argv: std.ArrayList([]const u8) = .empty;
    try argv.appendSlice(arena, &.{ args[1], ""build"", ""--print-configuration-path"" });
    var build_file: ?[]const u8 = null;
    var install_prefix: ?[]const u8 = null;
    var exe_dir: ?[]const u8 = null;
    var i: usize = 2;
    while (i < args.len) : (i += 1) {
        const arg = args[i];
        try argv.append(arena, arg);
        if (i + 1 >= args.len) continue;
        const value: *?[]const u8 = if (std.mem.eql(u8, arg, ""--build-file""))
            &build_file
        else if (std.mem.eql(u8, arg, ""-p"") or std.mem.eql(u8, arg, ""--prefix""))
            &install_prefix
        else if (std.mem.eql(u8, arg, ""--prefix-exe-dir""))
            &exe_dir
        else
            continue;
        i += 1;
        value.* = args[i];
        try argv.append(arena, args[i]);
    }

    const configure = try std.process.run(arena, io, .{ .argv = argv.items });
    try std.Io.File.stderr().writeStreamingAll(io, configure.stderr);
    switch (configure.term) {
        .exited => |code| if (code != 0) std.process.exit(code),
        else => return error.ZigBuildCrashed,
    }
    const configuration_path = std.mem.trim(u8, configure.stdout, "" \r\n"");
    if (configuration_path.len == 0) return error.NoConfigurationPath;

    const cwd = std.Io.Dir.cwd();
    var file = try cwd.openFile(io, configuration_path, .{});
    defer file.close(io);
    const configuration = try Configuration.loadFile(arena, io, file);
    const c = &configuration;

    const install_artifact = selectInstallArtifact(c, init.environ_map.get(""ZIGVS_DEBUG_ARTIFACT"")) orelse
        return error.NoInstallableArtifactFound;

    const build_root = if (build_file) |f| std.fs.path.dirname(f) orelse ""."" else ""."";
    const prefix = install_prefix orelse try std.fs.path.join(arena, &.{ build_root, ""zig-out"" });
    const ia = install_artifact.ptr(c).extended.get(c.extra).install_artifact;
    const dest_dir = switch (ia.bin_dir.value.?.unpack().?) {
        .prefix => prefix,
        .lib => try std.fs.path.join(arena, &.{ prefix, ""lib"" }),
        .bin => if (exe_dir) |d| try std.fs.path.resolve(arena, &.{ prefix, d }) else try std.fs.path.join(arena, &.{ prefix, ""bin"" }),
        .header => try std.fs.path.join(arena, &.{ prefix, ""include"" }),
        .sub_path => |s| try std.fs.path.join(arena, &.{ prefix, s.slice(c) }),
    };
    const sub_path = if (ia.bin_sub_path.value) |s| s.slice(c) else try binName(arena, c, compileStep(c, install_artifact));
    const path = try std.fs.path.resolve(arena, &.{ try std.process.currentPathAlloc(io, arena), dest_dir, sub_path });

    try std.Io.File.stdout().writeStreamingAll(io, path);
    try std.Io.File.stdout().writeStreamingAll(io, ""\n"");
}

fn selectInstallArtifact(c: *const Configuration, wanted: ?[]const u8) ?Configuration.Step.Index {
    const install = topLevelStep(c, ""install"") orelse return null;
    const installed = install.ptr(c).deps.slice(c);
    if (wanted) |name| {
        for (installed) |step| {
            if (!installsExecutable(c, step)) continue;
            const compile = compileStep(c, step).ptr(c).extended.get(c.extra).compile;
            if (std.mem.eql(u8, compile.root_name.slice(c), name)) return step;
        }
    }
    if (topLevelStep(c, ""run"")) |run_step| {
        for (run_step.ptr(c).deps.slice(c)) |dep| {
            if (dep.ptr(c).flags(c).tag != .run) continue;
            const producer = dep.ptr(c).extended.get(c.extra).run.producer.value orelse continue;
            for (installed) |step| {
                if (isInstallArtifact(c, step) and compileStep(c, step) == producer) return step;
            }
        }
    }
    for (installed) |step| {
        if (installsExecutable(c, step)) return step;
    }
    return null;
}

fn topLevelStep(c: *const Configuration, name: []const u8) ?Configuration.Step.Index {
    for (c.steps, 0..) |*step, index| {
        if (step.owner != .root or step.flags(c).tag != .top_level) continue;
        if (std.mem.eql(u8, step.name.slice(c), name)) return @fromBackingInt(@intCast(index));
    }
    return null;
}

fn isInstallArtifact(c: *const Configuration, step: Configuration.Step.Index) bool {
    if (step.ptr(c).flags(c).tag != .install_artifact) return false;
    return step.ptr(c).extended.get(c.extra).install_artifact.bin_dir.value != null;
}

fn installsExecutable(c: *const Configuration, step: Configuration.Step.Index) bool {
    if (!isInstallArtifact(c, step)) return false;
    const kind = compileStep(c, step).ptr(c).extended.get(c.extra).compile.flags3.kind;
    return kind == .exe or kind == .@""test"";
}

fn compileStep(c: *const Configuration, install_artifact: Configuration.Step.Index) Configuration.Step.Index {
    return install_artifact.ptr(c).deps.slice(c)[0];
}

fn binName(arena: std.mem.Allocator, c: *const Configuration, compile_step: Configuration.Step.Index) ![]const u8 {
    const compile = compile_step.ptr(c).extended.get(c.extra).compile;
    const target = compile.root_module.get(c).resolved_target.get(c).?.result.get(c);
    return std.zig.binNameAlloc(arena, .{
        .root_name = compile.root_name.slice(c),
        .cpu_arch = target.flags.cpu_arch.unwrap().?,
        .os_tag = target.flags.os_tag.unwrap().?,
        .ofmt = target.flags.object_format.unwrap().?,
        .abi = target.flags.abi.unwrap().?,
        .output_mode = compile.flags3.kind.toOutputMode(),
        .link_mode = compile.flags2.linkage.unwrap(),
        .version = if (compile.version.value) |v| try std.SemanticVersion.parse(v.slice(c)) else null,
    });
}
";
    }
}
