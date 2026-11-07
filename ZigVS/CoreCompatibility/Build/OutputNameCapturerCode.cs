namespace ZigVS.CoreCompatibility.Build
{
    /// <summary>Zig source of the folder mode output name capturer.</summary>
    internal static class OutputNameCapturerCode
    {
        /// <summary>The zig version <see cref="Default"/> is written for.</summary>
        internal const string TargetZigVersion = "0.16.0";

        /// <summary>
        /// Default capturer: a complete build runner for "zig build --build-runner". Prints the installed
        /// path of the executable to debug as the last line of stdout.
        /// </summary>
        internal const string Default =
@"//! ZigVS output name capturer (written for zig 0.16.0).
//!
//! ZigVS runs it as `zig build --build-file <build.zig> --build-runner <this file> <build arguments>`,
//! so zig compiles build.zig, its imports and its build.zig.zon dependencies exactly as for a normal
//! build. It runs only the configure phase (build()) and prints the installed path of the executable
//! to debug: the one the ""run"" step runs, otherwise the first installed exe or test.
//!
//! The setup mirrors lib/compiler/build_runner.zig of zig 0.16.0; update it when that changes.
const std = @import(""std"");
const builtin = @import(""builtin"");

pub const root = @import(""@build"");
pub const dependencies = @import(""@dependencies""); // std.Build reads it via @import(""root"")

pub fn main(init: std.process.Init.Minimal) !void {
    var arena_state = std.heap.ArenaAllocator.init(std.heap.page_allocator);
    defer arena_state.deinit();
    const arena = arena_state.allocator();
    var threaded: std.Io.Threaded = .init(arena, .{ .environ = init.environ, .argv0 = .init(init.args) });
    defer threaded.deinit();
    const io = threaded.io();

    // argv: self zig_exe zig_lib_dir build_root cache_root global_cache_root [user args...]
    const args = try init.args.toSlice(arena);
    if (args.len < 6) return error.MissingRunnerArguments;
    const cwd = std.Io.Dir.cwd();
    const zig_lib_directory: std.Build.Cache.Directory = .{ .path = args[2], .handle = try cwd.openDir(io, args[2], .{}) };
    const build_root_directory: std.Build.Cache.Directory = .{ .path = args[3], .handle = try cwd.openDir(io, args[3], .{}) };
    const local_cache_directory: std.Build.Cache.Directory = .{ .path = args[4], .handle = try cwd.createDirPathOpen(io, args[4], .{}) };
    const global_cache_directory: std.Build.Cache.Directory = .{ .path = args[5], .handle = try cwd.createDirPathOpen(io, args[5], .{}) };

    var graph: std.Build.Graph = .{
        .io = io,
        .arena = arena,
        .cache = .{
            .io = io,
            .gpa = arena,
            .manifest_dir = try local_cache_directory.handle.createDirPathOpen(io, ""h"", .{}),
            .cwd = try std.process.currentPathAlloc(io, arena),
        },
        .zig_exe = args[1],
        .environ_map = try init.environ.createMap(arena),
        .global_cache_root = global_cache_directory,
        .zig_lib_directory = zig_lib_directory,
        .host = .{ .query = .{}, .result = try std.zig.system.resolveTargetQuery(io, .{}) },
        .time_report = false,
    };
    graph.cache.addPrefix(.{ .path = null, .handle = cwd });
    graph.cache.addPrefix(build_root_directory);
    graph.cache.addPrefix(local_cache_directory);
    graph.cache.addPrefix(global_cache_directory);
    graph.cache.hash.addBytes(builtin.zig_version_string);

    const b = try std.Build.create(&graph, build_root_directory, local_cache_directory, dependencies.root_deps);

    // The subset of the standard runner's arguments that influences configure: -D options, install
    // dirs, and -Z (where to report missing lazy dependencies).
    var install_prefix: ?[]const u8 = null;
    var dir_list: std.Build.DirList = .{};
    var output_tmp_nonce: ?[16]u8 = null;
    var i: usize = 6;
    while (i < args.len) : (i += 1) {
        const arg = args[i];
        const has_next = i + 1 < args.len;
        if (std.mem.startsWith(u8, arg, ""-Z"") and arg.len == 18) {
            output_tmp_nonce = arg[2..18].*;
        } else if (std.mem.startsWith(u8, arg, ""-D"")) {
            const opt = arg[2..];
            if (std.mem.indexOfScalar(u8, opt, '=')) |eq| {
                _ = try b.addUserInputOption(opt[0..eq], opt[eq + 1 ..]);
            } else {
                _ = try b.addUserInputFlag(opt);
            }
        } else if ((std.mem.eql(u8, arg, ""-p"") or std.mem.eql(u8, arg, ""--prefix"")) and has_next) {
            i += 1;
            install_prefix = args[i];
        } else if (std.mem.eql(u8, arg, ""--prefix-exe-dir"") and has_next) {
            i += 1;
            dir_list.exe_dir = args[i];
        } else if (std.mem.eql(u8, arg, ""--prefix-lib-dir"") and has_next) {
            i += 1;
            dir_list.lib_dir = args[i];
        } else if (std.mem.eql(u8, arg, ""--prefix-include-dir"") and has_next) {
            i += 1;
            dir_list.include_dir = args[i];
        }
    }
    b.resolveInstallPrefix(install_prefix, dir_list);

    try b.runBuild(root); // build() returning void or !void

    if (graph.needed_lazy_dependencies.entries.len != 0) {
        // Same handshake as the standard runner: list the missing packages and exit with 3;
        // zig build fetches them and runs this runner again.
        var buffer: std.ArrayList(u8) = .empty;
        for (graph.needed_lazy_dependencies.keys()) |k| {
            try buffer.appendSlice(arena, k);
            try buffer.append(arena, '\n');
        }
        const s = std.fs.path.sep_str;
        const tmp_sub_path = ""tmp"" ++ s ++ (output_tmp_nonce orelse return error.MissingLazyDependencies);
        try local_cache_directory.handle.writeFile(io, .{
            .sub_path = tmp_sub_path,
            .data = buffer.items,
            .flags = .{ .exclusive = true },
        });
        std.process.exit(3);
    }

    const path = selectExecutable(b) orelse return error.NoInstallableArtifactFound;
    try std.Io.File.stdout().writeStreamingAll(io, path);
    try std.Io.File.stdout().writeStreamingAll(io, ""\n"");
}

/// The executable the top-level ""run"" step runs, otherwise the first installed exe or test.
fn selectExecutable(b: *std.Build) ?[]const u8 {
    if (b.top_level_steps.get(""run"")) |run_step| {
        for (run_step.step.dependencies.items) |dep| {
            const run = dep.cast(std.Build.Step.Run) orelse continue;
            const producer = run.producer orelse continue;
            if (installedPath(b, producer)) |path| return path;
        }
    }
    for (b.getInstallStep().dependencies.items) |dep| {
        const ia = dep.cast(std.Build.Step.InstallArtifact) orelse continue;
        if (ia.artifact.kind != .exe and ia.artifact.kind != .@""test"") continue;
        const dest_dir = ia.dest_dir orelse continue;
        return b.getInstallPath(dest_dir, ia.dest_sub_path);
    }
    return null;
}

/// Where the install step puts `artifact`, if it installs it.
fn installedPath(b: *std.Build, artifact: *std.Build.Step.Compile) ?[]const u8 {
    for (b.getInstallStep().dependencies.items) |dep| {
        const ia = dep.cast(std.Build.Step.InstallArtifact) orelse continue;
        if (ia.artifact != artifact) continue;
        const dest_dir = ia.dest_dir orelse continue;
        return b.getInstallPath(dest_dir, ia.dest_sub_path);
    }
    return null;
}
";
    }
}
