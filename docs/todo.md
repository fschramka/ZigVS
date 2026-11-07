# ZigVS TODO

## Open

### Console output of the debugged program goes to the Output window

Found while testing in VS: on F5 in folder mode the console window opens but stays empty; the
program's stdout and stderr appear in the *Output* window, mixed with debugger messages such as
"The thread … has exited".

Cause: `LaunchDebugTargetProvider` sets `fSendStdoutToOutputWindow = 1` ("route stdout and stderr to
the debug-output window"). Project mode does this only when the project property
`RedirectStdoutToOutput` is true (`MPFProj10-master/.../ProjectConfig.cs`, default false).

Fix: set it to 0 by default, and add a folder mode option *Redirect stdout to Output window*
(default off) for those who want the old behavior. No subsystem check is needed: a console program
then writes to its own console window, and a Windows-subsystem program has no console either way.
(zig's `Step.Compile.subsystem` is null unless `build.zig` sets it, and then no `--subsystem` is
passed; the compiler picks it, console for a normal `main`. That last part is in the compiler, not
in `lib`, so confirm it once with a test exe.)

### Rebuild

Folder mode offers Build and Clean, but no Rebuild: `FileContextProviderFactory` lists
`BuildContextTypes.RebuildContextType` only as a comment, and `FileContextProvider` creates no
Rebuild context. Add one that does Clean and then Build in a single command, with the same rules
as Clean (automatic clean, or the configured step) followed by `zig build` with the configuration's
arguments. Check in VS that *Build > Rebuild* then appears and runs once, not Clean and Build as two
separate runs.

### Show build progress in the VS status bar

Found while testing in VS: for C++/C# projects VS shows a progress bar at the bottom right of the
status bar while building or cleaning. For zig builds nothing moves, so it is not visible that a
build is running.

What zig offers: `std.Progress` (zig 0.16, `lib/std/Progress.zig`) draws the "[n/m] step" display
only when stderr is a console. ZigVS redirects it, so zig prints no progress at all. A parent process
can instead pass a pipe handle in the environment variable `ZIG_PROGRESS`; zig then sends its
progress tree over that pipe in a binary format (`Progress.zig`, `ipcThreadRun`/`serialize`; nodes
with `completed_count` and `estimated_total_count`).

Plan:
1. Find out how a folder mode build (VS runs the `LaunchCommand`) can drive the status bar progress
   (`IVsStatusbar.Progress` or the task status center), and whether a `LaunchCommand` can set an
   environment variable or whether ZigVS has to start zig itself.
2. If possible, read `ZIG_PROGRESS` and show completed/total steps of the root node.
3. Otherwise show an indeterminate progress (e.g. 10 % at start, then advancing to 100 % at the end),
   so the user at least sees that a build is running.

### A project's own `clean` step that deletes all of `.zig-cache`

ZigVS passes `--cache-dir .zig-cache\<config>`, so zig compiles and runs its build runner from inside
that folder. A `clean` step in `build.zig` that deletes all of `.zig-cache` tries to delete the
running build runner, which Windows refuses. Test with the `app` project. If it fails, run
`zig build clean` without `--cache-dir` (zig then uses its default `.zig-cache`), or document that a
`clean` step must not delete the folder zig runs from.

### F5 can still block the UI thread while the capturer runs

The capture is asynchronous now (`IOutputNameCapturer.CaptureAsync`), but VS calls
`ILaunchDebugTargetProvider.LaunchDebugTarget` synchronously. `LaunchDebugTargetProvider` waits with
`JoinableTaskFactory.Run`, so if VS calls it on the UI thread, VS does not respond until zig has
finished (seconds on the first F5 after a change of `build.zig`). Find out on which thread VS calls
it and whether the workspace API offers an asynchronous launch.

### Choose which executable to debug

When `build.zig` installs several executables, the capturer takes the one the `run` step runs,
otherwise the first installed one. Add an option naming the artifact to debug, for projects
without a `run` step.

### Keep the capturer in step with zig releases

The capturer (`ZigVS/CoreCompatibility/Build/OutputNameCapturerCode.cs`) rebuilds `std.Build.Graph`
the way zig's `lib/compiler/build_runner.zig` does. That setup changes between zig releases (it did
for 0.16: `std.Io`, `process.Init`). For each new zig version: compare with `build_runner.zig`,
update the capturer and `OutputNameCapturerCode.TargetZigVersion`, run the `Integration` tests.
Until then, users can edit it under *Tools > Options > ZigVS > Folder Mode > Output name capturer*;
failure messages name the zig version the capturer was written for.

### Document that Clean keeps the shared folders

ZigVS builds each configuration into `zig-out\<config>` (`--prefix-exe-dir`), but import libraries
and headers go to `zig-out\lib` and `zig-out\include`, which all configurations share. Clean leaves
them, because deleting them would also clean the other configurations. Say so in the README.

---

## How folder mode finds the exe to debug (F5)

1. `LaunchDebugTargetProvider` asks `FolderModeBuildArtifactResolver` for the exe.
2. `OutputNameCapturer` writes the capturer (option *Output name capturer*, stored as
   `BuildInfoRunner`) to `.zig-cache\<config>\ZigVSBuildInfoRunner.zig` and runs
   `zig build --build-file "<build.zig>" --build-runner "<capturer>" -Dtarget=… -Doptimize=…
   --cache-dir "…" --prefix-exe-dir "…"` in the project folder, with the same arguments as Build.
   zig compiles `build.zig` in place, with its imports and `build.zig.zon` dependencies, and runs
   the capturer instead of its standard build runner.
3. The capturer runs `build()` and prints the installed path of the exe to debug (the one the `run`
   step runs, otherwise the first installed exe/test) as the last line of stdout. Missing lazy
   dependencies are reported to zig, which fetches them and runs the capturer again.
4. The resolver checks that the file exists. If the capturer failed, it says so in the Output
   window (*General* pane) with the reason, and falls back to `<output dir>\<folder name>.exe`.

Nothing is cached; zig caches the compiled capturer itself.

## How Build > Clean works

Option *Clean* empty (default), or `uninstall` (the old default, which panics in zig 0.16): if
`zig build -l` lists a `clean` step, run `zig build clean`; otherwise delete `zig-out\<config>` and
`.zig-cache\<config>` (retried while files are in use, long paths supported, fails with the folder
name if something stays). Any other value is run as `zig build <value>`. Implemented in
`FolderModeCleanCommand` as a PowerShell script passed with `-EncodedCommand`, so paths need no
shell quoting.

---

## Done

Regression tests: project `ZigVS.Tests` (MSTest). Category `Integration` runs zig.exe from PATH
(inconclusive without it); category `Network` also needs internet access.

| Problem | Fix | Tests |
|---|---|---|
| `build.zig` that imports files relative to itself failed to compile (the capturer was a copy of `build.zig` in `.zig-cache`) | capturer runs as `--build-runner`; zig compiles `build.zig` in place | `RelativeImportInBuildZig_ExeIsFound`; confirmed in VS |
| `b.dependency(...)` / packages from `build.zig.zon` didn't compile | runner exposes `@dependencies` | `BuildZigUsesZonDependency_ExeIsFound` |
| lazy dependencies that were never fetched: nothing installed, wrong exe | runner reports them to zig like the standard runner (exit code 3) | `LazyDependencyNotDownloadedYet_IsFetchedAndExeIsFound` |
| build root was `.zig-cache\<config>`; files next to `build.zig` not found | real build root from `zig build` | `BuildZigReadsFileNextToIt_ExeIsFound` |
| `b.install_path`, `b.exe_dir` … were undefined during `build()` | runner calls `resolveInstallPrefix` | `BuildZigReadsInstallDirectories_ExeIsFound` |
| target and optimize mode of the configuration not passed | same arguments as Build | `OptimizeModeOfConfigurationIsPassed_ExeIsFound`, `TargetOfConfigurationIsPassed_LinuxExeWithoutExtensionIsFound` |
| `pub fn build(b) !void` didn't compile | `b.runBuild(root)` | `BuildFunctionReturnsErrorUnion_ExeIsFound` |
| only the file name was returned; exes outside `zig-out\<config>` not found | capturer prints the full installed path | `ExeInstalledToCustomDirectory_ExeIsFound`, `CapturerReturnsFullPath_ThatFileIsFound` |
| `b.graph.zig_exe` was empty | zig path from the runner's arguments | `BuildZigRunsZigAtConfigureTime_ExeIsFound` |
| names in `build.zig` clashed with the capturer (e.g. `fn graph`) | capturer is a separate module | `BuildZigDeclaresNamesTheCapturerUses_ExeIsFound` |
| a stale `BuildInfo.exe` answered after a failed compile | no separate exe; success = exit code of `zig build` | `CapturerFailsAfterAnEarlierSuccess_DoesNotAnswerWithOldName` |
| paths with spaces broke the capturer, Build and Clean | `CommandLine.Quote` for all paths | `ProjectPathWithSpaces_ExeIsFound`, `ProjectPathWithSpaces_PathsArriveAsOneArgument`, `ProjectPathWithSpacesOrSpecialCharacters_DirectoriesArriveAsOneArgument` |
| cached name never invalidated (watcher not enabled, not keyed by configuration) | cache removed | `BuildZigEditedBetweenTwoF5_NewExeIsFound`, `ConfigurationSwitchedBetweenTwoF5_ExeOfNewConfigurationIsFound` |
| reading stdout then stderr could deadlock | both read concurrently | `ChildWritesMuchToStderr_DoesNotDeadlock` |
| no timeout | timeout, process tree killed | `ProcessExceedsTimeout_IsStoppedAndReportsTimeout` |
| capture blocked its caller | `CaptureAsync` (UI thread: see Open) | `CaptureAsync_DoesNotBlockTheCallerWhileZigRuns` |
| errors swallowed, fallback to the folder name silent | errors reported; fallback announced with the reason | `ExceptionDuringCapture_IsReportedInResultAndOutput`, `CapturerFails_FallbackIsAnnouncedWithTheReason`, `CapturerFailsAndFallbackIsMissing_ResultSaysTheCapturerFailed` |
| `.zig-cache\<config>` missing before the first build | created before writing | `IntermediateDirectoryDoesNotExistYet_ExeIsFound` |
| anything `build()` printed to stdout became part of the name | last non-empty line | `BuildZigPrintsToStdout_ExeIsFound`, `BuildZigPrintsToStdout_LastLineIsTheAnswer` |
| typo "bold output file name"; no hint about the zig version | message fixed; names the capturer's zig version | `CapturerFails_MessageSpellsBuildOutputFileNameCorrectly`, `CapturerFails_MessageNamesZigVersionTheCapturerIsWrittenFor` |
| several exes: always the first one | prefer the exe behind the `run` step | `SeveralExes_ExeBehindRunStepIsFound` |
| Clean ran `zig build uninstall`, which panics in zig 0.16 | automatic Clean (see above) | `ProjectWithoutCleanStep_ConfigurationFoldersAreDeleted`, `ProjectWithCleanStep_ProjectCleanStepRuns`, `CleanOptionNamesAStep_ThatStepRuns` |
| Clean: files in use, long paths, special characters in paths | retries and a check afterwards, `\\?\` paths, encoded script | `FileInUse_CleanFailsAndNamesTheFolder`, `PathsLongerThanMaxPath_AreDeleted`, `ProjectPathWithSpacesAndSpecialCharacters_ConfigurationFoldersAreDeleted` |
