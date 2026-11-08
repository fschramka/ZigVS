# ZigVS TODO

## Open

### Show build progress in the VS status bar

Found while testing in VS: for C++/C# projects VS shows a progress bar at the bottom right of the
status bar while building or cleaning. For zig builds nothing moves, so it is not visible that a
build is running.

What zig offers: `std.Progress` (zig 0.16, `lib/std/Progress.zig`) draws the "[n/m] step" display
only when stderr is a console. VS redirects it, so zig prints no progress at all. A parent process
can instead pass a pipe handle in the environment variable `ZIG_PROGRESS`; zig then sends its
progress tree over that pipe in a binary format (`Progress.zig`, `ipcThreadRun`/`serialize`; nodes
with `completed_count` and `estimated_total_count`).

What VS offers (docs "Workspace build", Open Folder sample `WordCountActionProviderFactory.cs` in
microsoft/VSSDK-Extensibility-Samples): today ZigVS only hands VS a `BuildActionContext` with a
`LaunchCommand`, and VS runs it; ZigVS never learns when a build starts or ends, so it cannot drive
a progress bar. To do that, ZigVS has to run the build itself: an `IFileContextActionProvider`
(`[ExportFileContextActionProvider]` for the build context types) whose `IFileContextAction` also
implements `IVsCommandItem` with `CommandGroup` `16537f6e-cb14-44da-b087-d1387ce3bf57` and
`CommandId` `0x1000` (build), `0x1010` (rebuild), `0x1020` (clean). Its `ExecuteAsync` starts zig
(with a `ZIG_PROGRESS` pipe), writes the output to the *Build* pane (or `IBuildMessageService`, which
can also fill the *Error List*), and updates the status bar (`IVsStatusbar.Progress`).

Implemented for Build, Rebuild and Clean (Build verified in VS):

- `FileContextProvider` returns a `ZigBuildContext` (`IBuildConfigurationContext`) for all three
  instead of a `BuildActionContext`, so VS's own LaunchCommand action handles none of them.
- `BuildActionProviderFactory` (`[ExportFileContextActionProvider]` for the build, rebuild and clean
  context types, `IVsCommandActionProvider`, `VsCommandActionProviderOptions.SupportVsCommands`)
  returns a `BuildAction` (`IFileContextAction`, `IVsCommandItem`, command group `16537f6e-…`,
  `0x1000` build, `0x1010` rebuild, `0x1020` clean). Pattern taken from Node.js Tools
  (`TypeScriptActionProviderFactory.cs`).
- `BuildAction.ExecuteAsync` runs `FolderModeBuildRunner` (VS-free, tested) with the zig command
  (Build) or the PowerShell command (Clean, Rebuild): output line by line to the *Build* pane,
  progress 10 % → creeping to 90 % → 100 % plus the build animation in the status bar, cancellation
  via the token, result as `BuildProjectIncrementalResult`. Only start and end of the bar are real,
  the creep in between is time-based (see *Dropped: real build progress* below).

Errors and warnings of the build (`ZigDiagnosticParser`: `file:line:column: error|warning: message`
and `error: message` without a location; notes, `the following build command failed with exit code
N:`, `N compilation errors` and `process exited with error code N` skipped; duplicates removed) go
to the *Error List* through `BuildErrorList`, an `ErrorListProvider` with `ErrorTask`s in
`TaskCategory.BuildCompile` (pattern of MPF's `IdeBuildLogger.cs`): like C#/C++, every
Build/Rebuild/Clean clears all ZigVS build entries when it starts and adds its own at the end; line
and column are 0-based there. `IBuildMessageService` is not used: it has no way to remove entries
(they piled up with every build), and its native side crashed with an `AccessViolationException` for
messages with empty fields. ZLS diagnostics are handled by VS's LSP client (`publishDiagnostics`
replaces the list per file), not by ZigVS.

Relative error paths from sub-builds (a "solution" `build.zig` that runs `zig build` in another
folder via a Run step with `setCwd`): the child zig prints `src\main.zig:65:18: error: …` relative to
its own folder, then its own `failed command: zig build-exe …` (no `cd`), and only after that the
parent prints `failed command: cd <folder> && zig build …` (`Step.allocPrintCmd` writes
`cd {path} && ` unquoted; `Run.zig` passes the Run step's cwd). `ZigDiagnosticPaths` therefore
resolves each relative path after the build against all `cd` folders of the output (relative ones
against the working directory), then the working directory; the first folder where the file exists
wins, otherwise the working directory is used.

Check in VS: *Clean* and *Rebuild* run once each, with progress, output and cancellation like Build.
Verified in VS: build errors appear with *Build Only*, every build clears all entries (also those
of other `build.zig` files), double-click jumps to the error, also into a sub-build folder from a
solution `build.zig`. The jump uses `IVsTextManager.NavigateToLineAndColumn` (as MPF's
`IdeBuildLogger.NavigateTo`) with the 0-based line and column of the entry; `TaskProvider.Navigate`
landed one line too high. Still to check: Clean removes the entries.

### Keep the capturer in step with zig releases (recurring)

The capturer (`ZigVS/CoreCompatibility/Build/OutputNameCapturerCode.cs`) rebuilds `std.Build.Graph`
the way zig's `lib/compiler/build_runner.zig` does. That setup changes between zig releases (it did
for 0.16: `std.Io`, `process.Init`). For each new zig version: compare with `build_runner.zig`,
update the capturer and `OutputNameCapturerCode.TargetZigVersion`, run the `Integration` tests.
Until then, users can edit it under *Tools > Options > ZigVS > Folder Mode > Output name capturer*;
failure messages name the zig version the capturer was written for.

### Check in VS

Implemented, but only VS shows whether it works:

- F5 no longer waits in `LaunchDebugTarget`; the launch runs in the background and switches to the
  UI thread only to start the debugger. Check that F5 still starts debugging, also twice in a row,
  and that VS stays responsive on the first F5 after a change of `build.zig`.
- *Build > Rebuild* appears for `build.zig` and runs once (one run of Clean + Build, not two).
- Console program on F5: output in its console window; with *Redirect stdout to Output window* =
  `True` in the *Output* window. Confirm the default subsystem: a plain `main` without
  `exe.subsystem` gets a console window (zig's `Step.Compile.subsystem` is null unless set; the
  compiler then picks it).
- The `app` project, whose `clean` step may delete all of `.zig-cache`, cleans and rebuilds.

---

## How folder mode finds the exe to debug (F5)

1. `LaunchDebugTargetProvider` asks `FolderModeBuildArtifactResolver` for the exe.
2. `OutputNameCapturer` writes the capturer (option *Output name capturer*, stored as
   `BuildInfoRunner`) to `.zig-cache\<config>\ZigVSBuildInfoRunner.zig` and runs
   `zig build --build-file "<build.zig>" --build-runner "<capturer>" -Dtarget=… -Doptimize=…
   --cache-dir "…" --prefix-exe-dir "…"` in the project folder, with the same arguments as Build.
   zig compiles `build.zig` in place, with its imports and `build.zig.zon` dependencies, and runs
   the capturer instead of its standard build runner.
3. The capturer runs `build()` and prints the installed path of the exe to debug (the one named in
   the option *Debug artifact*, otherwise the one the `run` step runs, otherwise the first installed
   exe/test) as the last line of stdout. Missing lazy
   dependencies are reported to zig, which fetches them and runs the capturer again.
4. `LaunchDebugTarget` returns at once; this all runs on the thread pool, and the debugger is started
   on the UI thread. The program's stdout/stderr go to its console window unless the option
   *Redirect stdout to Output window* is set.
5. The resolver checks that the file exists. If the capturer failed, it says so in the Output
   window (*General* pane) with the reason, and falls back to `<output dir>\<folder name>.exe`.

Nothing is cached; zig caches the compiled capturer itself.

## How Build > Clean and Rebuild work

Option *Clean* empty (default), or `uninstall` (the old default, which panics in zig 0.16): if
`zig build -l` lists a `clean` step, run `zig build clean`; otherwise delete `zig-out\<config>` and
`.zig-cache\<config>` (retried while files are in use, long paths supported, fails with the folder
name if something stays). Any other value is run as `zig build <value>`. The project's own `clean`
step runs with a cache folder in `%TEMP%\ZigVS\clean-cache`, so it may delete all of `.zig-cache`
(Windows does not delete the running build runner). *Rebuild* runs Clean and then
`zig build <option Build>` in one command; the build only starts when Clean succeeded.
Implemented in `FolderModeCleanCommand`, `FolderModeRebuildCommand` and `FolderModeScript` as
PowerShell scripts passed with `-EncodedCommand`, so paths need no shell quoting.

---

## Dropped: real build progress and the active step

Wanted: the "[n/m] step" display and sub-builds in the *Build* pane, and a real progress bar instead
of the time-based creep in `FolderModeBuildRunner.AdvanceProgressAsync`. Dropped because zig 0.16
offers no stable way to get it (checked 2026-11-08 with zig 0.16 on Linux, `strace`):

- Without a terminal on stderr zig draws no progress, and VS redirects stderr.
- `ZIG_PROGRESS=<handle>` reaches only the `zig` process itself, which reports "Compile Build
  Script". `zig build` (`src/main.zig`, `cmdBuild`) starts the build runner without a progress node,
  so `ZIG_PROGRESS` is removed from the runner's environment and no step is ever reported.
- A sub-build Run step with inherited stdio (the default for `addSystemCommand`) is started without a
  progress node too (`Step/Run.zig`, `!inherit`), so its steps are never reported either.
- The format changed under the same variable name (node name `[40]u8` in A. Kelley's 2024 post,
  `[120]u8` in 0.16).
- What worked in a prototype, a patched copy of `lib/compiler/build_runner.zig` passed with
  `--build-runner`, is too fragile. `--verbose` (commands as steps start, including
  `cd <folder> && zig build`) plus `--summary all` (n/m at the end) was the remaining option; not
  taken.

Worth another look if zig's `zig build` passes its progress node on to the build runner.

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
| capture blocked its caller | `CaptureAsync` | `CaptureAsync_DoesNotBlockTheCallerWhileZigRuns` |
| errors swallowed, fallback to the folder name silent | errors reported; fallback announced with the reason | `ExceptionDuringCapture_IsReportedInResultAndOutput`, `CapturerFails_FallbackIsAnnouncedWithTheReason`, `CapturerFailsAndFallbackIsMissing_ResultSaysTheCapturerFailed` |
| `.zig-cache\<config>` missing before the first build | created before writing | `IntermediateDirectoryDoesNotExistYet_ExeIsFound` |
| anything `build()` printed to stdout became part of the name | last non-empty line | `BuildZigPrintsToStdout_ExeIsFound`, `BuildZigPrintsToStdout_LastLineIsTheAnswer` |
| typo "bold output file name"; no hint about the zig version | message fixed; names the capturer's zig version | `CapturerFails_MessageSpellsBuildOutputFileNameCorrectly`, `CapturerFails_MessageNamesZigVersionTheCapturerIsWrittenFor` |
| several exes: always the first one | prefer the exe behind the `run` step | `SeveralExes_ExeBehindRunStepIsFound` |
| Clean ran `zig build uninstall`, which panics in zig 0.16 | automatic Clean (see above) | `ProjectWithoutCleanStep_ConfigurationFoldersAreDeleted`, `ProjectWithCleanStep_ProjectCleanStepRuns`, `CleanOptionNamesAStep_ThatStepRuns` |
| Clean: files in use, long paths, special characters in paths | retries and a check afterwards, `\\?\` paths, encoded script | `FileInUse_CleanFailsAndNamesTheFolder`, `PathsLongerThanMaxPath_AreDeleted`, `ProjectPathWithSpacesAndSpecialCharacters_ConfigurationFoldersAreDeleted` |
| F5 could block the UI thread while zig ran | `LaunchDebugTarget` starts the launch in the background (check in VS) | `CaptureAsync_DoesNotBlockTheCallerWhileZigRuns` |
| several exes: no way to choose | option *Debug artifact* (environment variable `ZIGVS_DEBUG_ARTIFACT` for the capturer) | `SeveralExes_DebugArtifactOptionNamesOne_ThatExeIsFound`, `SeveralExes_DebugArtifactOptionNamesUnknownArtifact_ExeBehindRunStepIsFound`, `DebugArtifactName_IsPassedToZigInTheEnvironment`, `NoDebugArtifactName_EnvironmentVariableIsNotSet`, `EnvironmentVariables_ReachTheProcess` |
| console window stayed empty on F5; output went to the Output window | `fSendStdoutToOutputWindow` from the new option *Redirect stdout to Output window* (default off) | – (check in VS) |
| no Rebuild in folder mode | `FolderModeRebuildCommand`, Rebuild context type enabled | `ProjectWithoutCleanStep_StaleFilesAreDeletedAndExeIsBuilt`, `ProjectWithCleanStep_CleanStepRunsThenExeIsBuilt`, `CleanOptionNamesAStep_ThatStepRunsThenExeIsBuilt`, `BuildOptionNamesAStep_ThatStepRunsAfterClean`, `CleanFails_BuildDoesNotRun` |
| a project's `clean` step that deletes all of `.zig-cache` hit the running build runner | that step runs with a cache folder outside the project | `ProjectCleanStepDeletesAllOfZigCache_Succeeds` |
| shared folders not documented | README, "Folder mode: Build, Rebuild and Clean" | – |
