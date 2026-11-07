# ZigVS TODO

## Folder mode: output name capturer

When debugging starts in folder mode, ZigVS has to know which exe to launch. The "output name
capturer" finds it: it runs the configure phase of `build.zig` (the `build()` function, which only
declares the build graph) and reads the installed exe from the graph.

What you do in VS (folder mode):

1. *File > Open > Folder* on a folder that contains one or more projects, each with a `build.zig`.
2. In the startup item dropdown (next to the green start button) pick the `build.zig` of the
   project you want to run. In the configuration dropdown pick e.g. `x86_64-windows|Debug`.
3. *Build* (Ctrl+Shift+B) runs `zig build` for that project; the exe ends up in
   `<project>\zig-out\x86_64-windows-Debug\`.
4. *Start Debugging* (F5) has to know **which** exe in that folder to start. ZigVS can't simply
   take "the" exe: a project can install several, and the name is whatever `build.zig` says
   (`.name = "game"` → `game.exe`). The capturer finds it out. Its messages appear in the
   *Output* window (*View > Output*), pane *General*.

Involved code:

- `ZigVS/FolderMode/LaunchDebugTargetProvider.cs` (`LaunchDebuggerAsync`): asks for the exe path.
- `ZigVS/CoreCompatibility/Build/FolderModeBuildArtifactResolver.cs`: calls the capturer, falls back
  to the folder name, looks for the exe in the output dir.
- `ZigVS/FolderMode/BuildInfo.cs` (`GetExeName`): generates, compiles and runs the capturer, caches
  the result.
- `ZigVS/Options/FolderModeOptions.cs` (`BuildInfoCapturer`, `DefaultCode`): the capturer's Zig code.

How it works today:

1. `BuildInfo.cs` writes `<project>\.zig-cache\<config>\BuildInfo.zig` = text of `build.zig` + the
   capturer code from Tools > Options.
2. Runs `zig build-exe BuildInfo.zig` in that folder, then runs `BuildInfo.exe`.
3. The capturer's `main()` sets up a `std.Build`, calls `build(builder)`, and prints the basename
   of the first installed `exe`/`test` artifact.
4. The resolver looks for `<output dir>\<name>[.exe]`. If the capturer returned nothing, it uses
   the project folder name.

Status labels: **tested** means reproduced with zig 0.16.0 (Windows); **code** means found by
reading the code.

Regression tests: project `ZigVS.Tests` (MSTest). Tests in the category `Integration` run zig.exe
from PATH and are inconclusive without it. Not covered by tests: 15 (only
the VS-free part: `CaptureAsync` must not block), 20 (needs a package download), and the Clean risks
"own clean step deletes its runner" and "Rebuild".

---

### Planned fix: run the capturer as a custom `zig build` runner

`zig build --build-runner <file>` compiles `build.zig` exactly as a normal build does (its own
module rooted at the project folder, `build.zig.zon` dependencies, `@dependencies`, real build root)
and runs `<file>` instead of zig's standard build runner. The capturer becomes that file.

Prototype (tested on a project with a subfolder import, `b.dependency`, a custom `exe_dir`,
`standardTargetOptions`, `!void`; it returned the same exe the real ZigVS build produced, for Debug
and ReleaseFast, run from the project folder and via `--build-file` from another folder):

```zig
//! ZigVS output name capturer. Run by `zig build --build-runner <this file>`, so zig wires up
//! build.zig, its imports and its build.zig.zon dependencies exactly as for a normal build.
//! Runs only the configure phase (build()) and prints the installed path of the first exe.
const std = @import("std");
pub const root = @import("@build");
pub const dependencies = @import("@dependencies"); // std.Build reads it via @import("root")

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
            .manifest_dir = try local_cache_directory.handle.createDirPathOpen(io, "h", .{}),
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

    const b = try std.Build.create(&graph, build_root_directory, local_cache_directory, dependencies.root_deps);

    // the subset of the standard runner's arguments that influences configure: -D options and install dirs
    var install_prefix: ?[]const u8 = null;
    var dir_list: std.Build.DirList = .{};
    var i: usize = 6;
    while (i < args.len) : (i += 1) {
        const arg = args[i];
        const has_next = i + 1 < args.len;
        if (std.mem.startsWith(u8, arg, "-D")) {
            const opt = arg[2..];
            if (std.mem.indexOfScalar(u8, opt, '=')) |eq| {
                _ = try b.addUserInputOption(opt[0..eq], opt[eq + 1 ..]);
            } else {
                _ = try b.addUserInputFlag(opt);
            }
        } else if ((std.mem.eql(u8, arg, "-p") or std.mem.eql(u8, arg, "--prefix")) and has_next) {
            i += 1;
            install_prefix = args[i];
        } else if (std.mem.eql(u8, arg, "--prefix-exe-dir") and has_next) {
            i += 1;
            dir_list.exe_dir = args[i];
        } else if (std.mem.eql(u8, arg, "--prefix-lib-dir") and has_next) {
            i += 1;
            dir_list.lib_dir = args[i];
        } else if (std.mem.eql(u8, arg, "--prefix-include-dir") and has_next) {
            i += 1;
            dir_list.include_dir = args[i];
        }
    }
    b.resolveInstallPrefix(install_prefix, dir_list);

    try b.runBuild(root); // build() returning void or !void

    for (b.getInstallStep().dependencies.items) |dep| {
        if (dep.cast(std.Build.Step.InstallArtifact)) |ia| {
            if (ia.artifact.kind == .exe or ia.artifact.kind == .@"test") {
                const path = b.getInstallPath(ia.dest_dir.?, ia.dest_sub_path);
                try std.Io.File.stdout().writeStreamingAll(io, path);
                return;
            }
        }
    }
    return error.NoInstallableArtifactFound;
}
```

C# changes for the planned fix:

- [x] `FolderModeOptions.cs`: replace `DefaultCode` with the runner above. Store it under a new
      option name (e.g. `BuildInfoRunner`) so capturer snippets users saved under the old
      `BuildInfoCapturer` key don't override it (they are appended snippets and can't work as a
      runner). Say in the option description that it is a complete `--build-runner` file.
- [x] `BuildInfo.cs`: write the runner to `<intermediate dir>\ZigVSBuildInfoRunner.zig` (create the
      folder first). Do not copy `build.zig`.
- [x] `BuildInfo.cs`: run, with the `build.zig` folder as working directory:
      `zig build --build-file "<build.zig>" --build-runner "<runner>" <args>`, where `<args>` are
      the same as the real build (`Build.CreateBuildCommand` in `ZigVS/FolderMode/Build.cs`:
      `-Dtarget`, `-Doptimize`, `--cache-dir`, `--prefix-exe-dir`), without `--verbose`.
- [x] `BuildInfo.cs`: success = exit code 0. Result = last non-empty line of stdout. The
      `BuildInfo.exe` compile-then-run step goes away.
- [x] Resolver: no change needed. The capturer now returns an absolute path and
      `Path.Combine(outputDirectory, absolutePath)` returns the absolute path unchanged. Optionally
      make this explicit with `Path.IsPathRooted`.
- [x] Test with the default `zig init` template, a project with subfolder imports, a project with
      `build.zig.zon` dependencies, a project with a custom `exe_dir`, a `!void` build function, and
      a path containing spaces.

---

### Problems the planned fix solves

#### 1. Relative imports in `build.zig` fail — **tested**

`BuildInfo.cs:111` copies the text of `build.zig` into the intermediate dir. Zig resolves
`@import("folder/file.zig")` relative to the compiled file, so it looks in
`.zig-cache\<config>\folder\file.zig` → `FileNotFound`. This is the bug that started this list.

**Example:** `C:\Dev\Game\build.zig` starts with `const common = @import("build/buildCommon.zig");`
and names the exe `client`. Ctrl+Shift+B works and produces `client.exe`. F5 does not: the Output
window shows `unable to load 'buildCommon.zig': FileNotFound`, followed by "Could not resolve the
debug target executable … Attempted: …\zig-out\x86_64-windows-Debug\Game.exe".

Fix: the runner. `zig build` compiles `build.zig` in place.

#### 2. `b.dependency(...)` / `@import("<package>")` in `build.zig` don't compile — **tested**

`std.Build.dependency` reads `@import("root").dependencies`. With `build-exe`, root is
`BuildInfo.zig`, which has no `dependencies`:
`error: root source file struct 'BuildInfo' has no member named 'dependencies'`.
The default capturer also passes an empty `available_deps`.

**Example:** `build.zig.zon` lists a package `zlib`, and `build.zig` links it with
`b.dependency("zlib", .{})`. Ctrl+Shift+B works. On F5 the Output window shows
`root source file struct 'BuildInfo' has no member named 'dependencies'`. Whether the debugger
still starts depends on luck (see problem 16): folder `streamSource` with exe `streamSource.exe`
works, folder `backend` with exe `server.exe` doesn't.

Fix: the runner. `zig build` provides `@dependencies`; the runner exposes it as
`pub const dependencies` and passes `dependencies.root_deps`.

#### 3. Build root is the intermediate dir — **code**

The capturer sets build root, local cache, global cache and zig lib dir all to `cwd()`, which is
`.zig-cache\<config>`. Anything `build()` does with files at configure time resolves against the
wrong folder (`b.pathFromRoot`, reading a config file, checking that a file exists).

**Example:** `build.zig` reads `version.txt`, which sits next to it, and names the exe
`game-1.4`. Ctrl+Shift+B finds `C:\Dev\Game\version.txt`. On F5 the capturer looks for
`C:\Dev\Game\.zig-cache\x86_64-windows-Debug\version.txt`, fails, and ZigVS looks for `Game.exe`,
which doesn't exist.

Fix: the runner gets the real directories from `zig build` (argv[2..5]).

#### 4. `resolveInstallPrefix` is never called — **code**

`b.install_path`, `b.install_prefix`, `b.exe_dir`, `b.lib_dir`, `b.h_dir` stay `undefined` while
`build()` runs. Build files that read them (e.g. to set a per-config `exe_dir`) read garbage.

**Example:** `streamSource/build.zig` does `if (std.mem.eql(u8, b.exe_dir, default_exe_dir))` and
`b.pathJoin(&.{ b.install_path, "bin" })` so that a plain `zig build` puts the exe in
`zig-out\x86_64-windows-Debug`. In the capturer both values are uninitialized memory, so the
capturer crashes or computes nonsense, and F5 falls back to the folder name.

Fix: the runner parses `--prefix`/`--prefix-*-dir` and calls `b.resolveInstallPrefix`.

#### 5. The real build's options are not passed — **code**

No `-Dtarget`/`-Doptimize`/`--prefix-exe-dir` reach the capturer, so `standardTargetOptions`,
`standardOptimizeOption` and custom `b.option(...)`s take their defaults. An exe name or folder that
depends on them can differ from the real build.

**Example:** `build.zig` names the exe `game-debug` in Debug and `game` otherwise. You pick
`x86_64-windows|ReleaseFast` in the configuration dropdown and press F5. The build produces
`zig-out\x86_64-windows-ReleaseFast\game.exe`, but the capturer never sees `-Doptimize=ReleaseFast`,
assumes Debug, and answers `game-debug.exe`, which doesn't exist in that folder.

Fix: pass the `CreateBuildCommand` arguments; the runner feeds `-D` options to
`addUserInputOption`/`addUserInputFlag`.

#### 6. `pub fn build(b) !void` doesn't compile — **code**

The capturer calls `build(builder);` without `try` → "error union is ignored".

**Example:** `build.zig` reads a file with `try`, so its signature has to be
`pub fn build(b: *std.Build) !void`. `zig build` accepts that. On F5 the Output window shows
`error: error union is ignored` from `BuildInfo.zig`, a file the user never wrote.

Fix: the runner calls `b.runBuild(root)`, which handles `void` and `!void`.

#### 7. Only the file name is returned — **code**

The capturer prints `basename(dest_sub_path)` and the resolver only looks in
`zig-out\<config>`. An exe installed elsewhere (custom `dest_dir`, custom `exe_dir`) is not found.

**Example:** `build.zig` installs the tool with
`b.addInstallArtifact(exe, .{ .dest_dir = .{ .override = .{ .custom = "tools" } } })`, so it lands in
`zig-out\tools\converter.exe`. The capturer correctly answers `converter.exe`, but ZigVS only looks
in `zig-out\x86_64-windows-Debug\` and reports "not found".

Fix: the runner prints `b.getInstallPath(ia.dest_dir.?, ia.dest_sub_path)`, the full path.

#### 8. `graph.zig_exe` is empty — **code**

The capturer sets `.zig_exe = ""`. A `build()` that uses `b.graph.zig_exe` at configure time gets
an empty string.

**Example:** `build.zig` runs `b.run(&.{ b.graph.zig_exe, "version" })` to embed the zig version in
the program. Ctrl+Shift+B works. On F5 the capturer tries to start a program named `""`, fails,
and ZigVS falls back to the folder name.

Fix: the runner uses argv[1], the zig that runs the build.

#### 9. Capturer and `build.zig` share one namespace — **code**

Because the capturer is appended to `build.zig`, a `build.zig` that declares `main`, or anything
named like the capturer's declarations, fails to compile.

**Example:** `build.zig` has a helper `fn graph(b: *std.Build) void` that prints the step graph.
Zig forbids a local variable with the same name as a top-level declaration, and the capturer's
`main()` has a local `var graph`. On F5 the Output window shows
`local variable shadows declaration of 'graph'`, again in a file the user never wrote.

Fix: the runner is a separate file; `build.zig` is its own module.

#### 10. Stale `BuildInfo.exe` is run after a failed compile — **code**

`BuildInfo.cs:113-115` deletes only the old `BuildInfo.zig`, not the old `BuildInfo.exe`. Success is
detected with `File.Exists(BuildInfo.exe)` (`BuildInfo.cs:140`). If the compile fails after an
earlier successful one, the old exe still exists and is run, returning the old name.

**Example:** On Monday F5 works; the capturer's `BuildInfo.exe` answers `game.exe`. On Tuesday you
rename the exe to `client` and move build code into `build\common.zig` (problem 1). Ctrl+Shift+B
builds `client.exe`. On F5 the capturer fails to compile, but Monday's `BuildInfo.exe` is still in
`.zig-cache` and answers `game.exe`. `zig build` doesn't delete old outputs, so `game.exe` is still
in `zig-out`, and VS starts debugging Monday's program. Nothing in the UI says so.

Fix: the runner has no separate exe; success is the exit code of `zig build`. (If the old approach
is kept: delete `BuildInfo.exe` before compiling and check the exit code.)

#### 11. Paths are not quoted — **code**

`BuildInfo.cs:126`: `Arguments = BuildCommand_buildexe + " " + l_BuildInfoPathString`. A project
path with spaces breaks the command.

**Example:** The project is in `C:\Users\Max Muster\Projects\Game`. Zig receives
`C:\Users\Max` and `Muster\Projects\Game\.zig-cache\…\BuildInfo.zig` as two arguments, the
capturer never compiles, and F5 always uses the folder name fallback.

Fix: quote every path argument in the new command.

---

### Other problems in the same code path

#### 12. The cache watcher never fires — **code**

`BuildInfo.cs:83-95` creates a `FileSystemWatcher` but never sets `EnableRaisingEvents = true`, so
`OnChanged` never runs. Once a name is captured, it stays cached until another `build.zig` is
selected or VS restarts. Editing `build.zig` has no effect.

Also:

- `OnChanged` only reacts to `build.zig` itself, not to imported files, `build.zig.zon` or
  packages.
- The cache is not keyed by configuration. Switching Debug → ReleaseFast keeps the old result. With
  full paths (problem 7) this would launch the wrong configuration's exe.
- The old watcher is replaced without being disposed (leak).
- Static fields are shared without synchronization (`// ToDo atomic`).

**Example:** F5 works and starts `game.exe`. You change `.name = "game"` to `.name = "client"` in
`build.zig` and press F5 again. The build produces `client.exe`, but ZigVS still has `game.exe`
cached and starts the old `game.exe` that is still in `zig-out`. After *Build > Clean* you get
"not found" instead. Only restarting VS or switching the startup item to another `build.zig` and
back helps. The same goes for switching the configuration dropdown: once the capturer returns full
paths (problem 7), Debug → ReleaseFast would keep starting the Debug exe.

Fix: key the cache by (build.zig path, configuration). Enable the watcher with
`IncludeSubdirectories = true`, react to `*.zig` and `*.zon` changes and ignore `.zig-cache` and
`zig-out`; dispose the old watcher. Or simpler: drop the cache. `zig build` caches the compiled
runner itself, so a run only costs the configure phase. Measure before deciding.

#### 13. Process output can deadlock — **code**

`BuildInfo.cs:134-135` reads stdout to the end, then stderr. If the child fills the stderr pipe
while ZigVS is still waiting for stdout to close, both block forever (classic redirected-pipe
deadlock; `zig build-exe` with many errors can do this). The second process (`BuildInfo.exe`,
line 151-166) redirects stderr and never reads it, same risk, e.g. a `build()` that prints a lot with
`std.debug.print`.

**Example:** After a zig upgrade, `build.zig` uses several APIs that were removed, so zig reports
hundreds of lines of errors. You press F5 and the debugger never starts; no message appears in the
Output window. Depending on the thread the launch runs on, VS itself may stop responding and has
to be ended in the Task Manager.

Fix: read stdout and stderr concurrently (`ReadToEndAsync` on both, or
`OutputDataReceived`/`ErrorDataReceived`).

#### 14. No timeout — **code**

`WaitForExit()` without a timeout. A hanging zig (e.g. fetching a package) blocks the debug launch
forever.

**Example:** (mainly relevant after the planned fix, which runs `zig build`) `build.zig.zon` points
to a package on GitHub, and you are on a train with no network. The download waits for the
network, F5 seems to do nothing, and there is no message and no way to cancel it.

Fix: `WaitForExit(timeout)`, kill the process, log, fall back.

#### 15. Synchronous work on the debug launch path — **code**

`GetExeName` is synchronous, uses `JoinableTaskFactory.Run` with `VSTHRD002` suppressed, and waits
for two processes, while its caller `LaunchDebuggerAsync` is async.

**Example:** The first F5 after opening the folder compiles the capturer, which can take several
seconds. If the launch runs on the UI thread, VS doesn't respond to clicks or typing during that
time and looks frozen.

Fix: make it `GetExeNameAsync`, await the options, and await the process exit off the UI thread.

#### 16. Errors are swallowed, the fallback hides them — **code**

- `BuildInfo.cs:172`: `catch { }` discards every exception (e.g. the intermediate dir doesn't exist,
  the file is locked).
- When the capturer fails, the resolver silently uses the folder name. If `<folder>.exe` exists,
  debugging starts and nobody notices the capturer is broken. If the exe name differs from the
  folder name, the user gets "Could not resolve the debug target executable" with no hint that the
  capturer failed.

**Example:** In folder `streamSource`, whose exe is `streamSource.exe`, F5 works even though the
capturer has been failing all along, so nobody notices the problem. In folder `backend`, whose exe
is `server.exe`, F5 says "Could not resolve the debug target executable … Attempted:
…\zig-out\x86_64-windows-Debug\backend.exe". You never asked for `backend.exe`, and the message
doesn't say that the capturer failed or why.

Fix: log the exception message in the catch. When the fallback is used, write a line to the output
pane: "Output name capturer failed, using folder name '<name>'" (plus the capturer's stderr).

#### 17. Intermediate dir may not exist — **code**

`BuildInfo.cs:117` writes into `.zig-cache\<config>` without creating it. If that configuration
has never been built, `WriteAllText` throws, the `catch { }` swallows it, and the folder name
fallback is used.

**Example:** You clone a repository (`.zig-cache` is not in git), pick
`x86_64-windows|ReleaseFast` and press F5. If F5 asks for the exe name before that configuration
has ever been built, there is no `.zig-cache\x86_64-windows-ReleaseFast` folder yet. Writing the
capturer file fails silently and ZigVS falls back to the folder name.

Fix: `Directory.CreateDirectory(i_intDirectory)` before writing.

#### 18. Anything printed to stdout corrupts the name — **code**

The whole stdout of the capturer is the result. A `build()` that prints to stdout breaks it.

**Example:** `build.zig` prints `using vendored SDK` to stdout when it can't find an installed SDK.
The capturer's answer becomes `using vendored SDK` + line break + `game.exe`, and ZigVS looks for
a file with that whole text as its name. Because the answer is not empty, the folder name fallback
isn't even tried, and F5 fails.

Fix: take the last non-empty line of stdout (or print the name behind a marker such as
`ZIGVS_EXE=`).

#### 19. Typo in the error message — **code**

`BuildInfo.cs:142`: "Could not get bold output file name" → "Could not get build output file name".

**Example:** A user copies "Could not get bold output file name" from the Output window into a
search engine or into an issue. Searches for "build output file name" don't find it, and the word
"bold" makes the message look like it's about text formatting.

#### 24. Build arguments are not quoted — **code**

`Build.CreateBuildCommand` (now `FolderModeBuildArguments.Create`) appends `--cache-dir <path>` and
`--prefix-exe-dir <path>` without quotes. This affects Build and Clean, not only the capturer
(problem 11), and the planned fix reuses these arguments for the capturer.

**Example:** The project is in `C:\Users\Max Muster\Projects\Game`. Ctrl+Shift+B passes
`--cache-dir C:\Users\Max` and then `Muster\Projects\Game\.zig-cache\…` as a separate argument, which
zig reads as a step name.

Fix: quote both paths (Windows command line rules: double the backslashes in front of a quote).

---

### Limits that remain after the planned fix

#### 20. Lazy dependencies that were never fetched — **code**

`b.lazyDependency` returns `null` for a package that hasn't been downloaded. The standard runner
then tells `zig build` to fetch it and runs again; the custom runner doesn't. `build()` may then
not install the exe → no name.

**Example:** `build.zig.zon` marks a large package as `.lazy = true` because only some projects
need it. On a fresh clone you press F5. If the capturer runs before the build has downloaded the
package, `build()` sees `null`, installs nothing, and ZigVS falls back to the folder name. After
the build has run once, F5 works, which makes the problem look random.

Fix: run the capturer after the real build (packages are fetched by then). The debug launch builds
first anyway; make sure the order is build → capture.

#### 21. Only the first installed exe/test is used — **code**

With several exes in the install step, the first one wins. The user can't choose.

**Example:** `build.zig` installs `game.exe` and then `level-editor.exe`. You want to debug the
editor, but F5 always starts `game.exe`, because it was installed first. The only way to change
this is to reorder `build.zig`.

Fix (later): if there is more than one, prefer the exe behind the `run` step, or add an option
naming the artifact to debug.

#### 22. Coupled to zig's internals — **code**

Both the old capturer and the runner rebuild `std.Build.Graph` the way zig's
`lib/compiler/build_runner.zig` does. That setup changes between zig releases (it did for 0.16:
`std.Io`, `process.Init`), so the runner must be updated for each zig version.

**Example:** You install the next zig release. Ctrl+Shift+B works, because it uses zig's own
build runner. F5 fails, because the capturer uses a `std.Build` API that changed, with an error
like `struct 'Graph' has no member named …`. Until ZigVS is updated, you can only edit the
capturer under *Tools > Options > ZigVS > Folder Mode*, setting *Output name capturer*.

---

## Folder mode: Build > Clean

Involved code:

- `ZigVS/FolderMode/FileContextProvider.cs:119-140`: creates the Clean command VS shows as
  *Build > Clean [project]build.zig*.
- `ZigVS/Options/FolderModeOptions.cs:90-94`: option *Clean*, default `uninstall`.
- `ZigVS/FolderMode/Build.cs` (`CreateBuildCommand`): adds `-Dtarget`, `-Doptimize`,
  `--cache-dir .zig-cache\<config>`, `--prefix-exe-dir zig-out\<config>`.

What Clean should do: the same as in C++/C# projects in VS. Remove everything Build created for
the selected configuration (intermediate files and outputs), so the next Build starts from
scratch. For ZigVS that is `.zig-cache\<config>` and `zig-out\<config>`, the two folders ZigVS
builds each configuration into.

#### 23. Clean fails for every project — **tested**

Clean runs `zig build uninstall <configuration arguments>`. `uninstall` is zig's counterpart of
`make uninstall`: remove the files `install` copied to the install folder. It is not a VS Clean
(it would not touch `.zig-cache`), and in zig 0.16 it isn't implemented at all:
`std/Build.zig:1133` is `@panic("TODO implement https://github.com/ziglang/zig/issues/14943")`.
Zig still lists the step for every project, so Clean crashes everywhere with the default
settings. A `clean` step defined in `build.zig` is never used, because ZigVS asks for `uninstall`.

Tested with zig 0.16 on a minimal project: `zig build uninstall` panics; `zig build clean` on a
project without a `clean` step fails with `error: no step named 'clean'`.

**Example:** Startup item `[app]build.zig`, configuration `x86_64-windows|Debug`. *Build > Build*
works. *Build > Clean* shows in the Output window:

```
------ Clean started: Project: build, Configuration: x86_64-windows|Debug ------
thread 8036 panic: TODO implement https://github.com/ziglang/zig/issues/14943
…\lib\std\Build.zig:1133:5: … in makeUninstall (build_zcu.obj)
…
D:\…\okeanos\EXEC : error : unable to read results of configure phase from
'.zig-cache\x86_64-windows-Debug\tmp\3fd12c20c2bffc51': FileNotFound
Clean failed.
```

The last error is only a follow-on: zig's build runner crashed, so `zig build` found no result to
read. `build.zig` has a `clean` step, and `zig build clean` works on the command line.

Workaround until fixed: *Tools > Options > ZigVS > Folder Mode > Clean* = `clean`. This applies to
all projects; projects without a `clean` step then fail with `no step named 'clean'`.

Fix:

- [x] Clean decides per project, when the user clicks Clean:
  1. `build.zig` has a `clean` step → run `zig build clean <configuration arguments>`.
  2. otherwise → ZigVS deletes `zig-out\<config>` and `.zig-cache\<config>`.
- [x] The decision has to happen at click time. VS asks ZigVS for the Clean command up front
      (`GetContextsForFileAsync`, called often), so running zig there would slow VS down. The
      Clean `LaunchCommand` becomes `powershell.exe -EncodedCommand …` (implemented instead of
      `cmd.exe /d /c …`: the encoded script needs no quoting for `&`, `%`, `!`, parentheses or
      spaces; folders are deleted with `rd /s /q "\\?\<path>"`, retried while files are in use, and
      checked afterwards): run `zig build -l <configuration arguments>`
      (lists the project's steps, one per line, indented by two spaces), check for a `clean` entry,
      then take branch 1 or 2.
- [x] Never use `uninstall`. Treat a saved value `uninstall` (stored in almost every user's
      settings, since it was the default) like an empty value = the automatic behavior above. Any
      other value is used as before, as the step name to run.
- [x] Update the option's description: empty = automatic, otherwise the name of the step to run.
- [ ] Rebuild: VS probably runs Clean before Build, so Rebuild is likely broken too. Verify after
      the fix.

Things that can go wrong on Windows (VS is Windows only):

- **Files in use can't be deleted.** Windows refuses to delete a running exe, a loaded DLL, or a
  file another program holds open. Typical cases: the program is still running outside the
  debugger; the folder is open in Explorer or is the current folder of a terminal; antivirus
  (Windows Defender) is scanning a freshly built exe; a PDB is still open in VS after a debug
  session. Result: Clean leaves files or the folder behind. Mitigation: retry a few times with a
  short wait, then report exactly which path could not be deleted ("close `app.exe`").
- **`rmdir /s /q` doesn't reliably report failure.** It can delete part of a folder and still
  exit with 0. Mitigation: after deleting, check whether the folders still exist and fail Clean
  with a clear message if they do.
- **The project's own `clean` step can hit the same lock.** ZigVS passes
  `--cache-dir .zig-cache\<config>`, so zig compiles and runs its build runner from inside that
  folder. If `build.zig`'s `clean` step deletes all of `.zig-cache`, it tries to delete the
  running build runner exe, which Windows refuses. Test this with the `app` project; if it fails,
  run `zig build clean` without `--cache-dir` (zig then uses its default `.zig-cache`), or
  document that a `clean` step must not delete the folder zig runs from.
- **Long paths.** `.zig-cache` contains deep paths (`o\<32 hex characters>\…`). Together with a
  deep project folder they can exceed the classic 260 character limit (MAX_PATH), and delete
  commands then fail. Mitigation: pass paths to `rmdir` with the `\\?\` prefix, and test with a
  deep project folder.
- **`cmd.exe` quoting.** Project paths with spaces, or with characters cmd treats specially
  (`&`, `^`, `%`, `!`, `(`, `)`, e.g. a folder named `R&D`), break an unquoted or badly quoted
  command line. Mitigation: quote every path, escape `%`, and test with such a folder name.
- **Shared folders stay.** ZigVS only moves the exe folder per configuration (`--prefix-exe-dir`).
  Import libraries (`.lib`) and headers go to `zig-out\lib` and `zig-out\include`, which all
  configurations share. Clean leaves them, because deleting them would also clean the other
  configurations. Document this.

Fix: keep the runner minimal and close to `build_runner.zig`. On a compile error, say which zig
version the runner was written for (the current message already hints at a version mismatch).
