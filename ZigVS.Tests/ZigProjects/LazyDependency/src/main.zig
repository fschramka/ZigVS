//! Greets the name given with --name, parsed with zig-clap.
const std = @import("std");
const clap = @import("clap");

pub fn main(init: std.process.Init) !void {
    const params = comptime clap.parseParamsComptime(
        \\-h, --help         Display this help and exit.
        \\-n, --name <str>   Who to greet.
        \\
    );

    var diag = clap.Diagnostic{};
    var res = clap.parse(clap.Help, &params, clap.parsers.default, init.minimal.args, .{
        .diagnostic = &diag,
        .allocator = init.gpa,
    }) catch |err| {
        try diag.reportToFile(init.io, .stderr(), err);
        return err;
    };
    defer res.deinit();

    if (res.args.help != 0) {
        std.debug.print("usage: greeter [--name <str>]\n", .{});
        return;
    }
    std.debug.print("Hello, {s}!\n", .{res.args.name orelse "world"});
}
