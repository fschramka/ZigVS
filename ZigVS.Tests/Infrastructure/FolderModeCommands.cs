namespace ZigVS.Tests.Infrastructure
{
    using System;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using ZigVS.CoreCompatibility;
    using ZigVS.CoreCompatibility.Build;
    using ZigVS.CoreCompatibility.Processes;

    internal static class FolderModeCommands
    {
        internal static readonly FolderModeConfiguration Debug = TestProject.Debug;
        internal static readonly FolderModeConfiguration Fast = TestProject.Fast;

        internal static string BuildZigWithStep(string stepName) => $$"""
            const std = @import("std");

            pub fn build(b: *std.Build) void {
                const target = b.standardTargetOptions(.{});
                const optimize = b.standardOptimizeOption(.{});
                const exe = b.addExecutable(.{
                    .name = "game",
                    .root_module = b.createModule(.{
                        .root_source_file = b.path("src/main.zig"),
                        .target = target,
                        .optimize = optimize,
                    }),
                });
                b.installArtifact(exe);

                const marker = b.addUpdateSourceFiles();
                marker.addBytesToSource("ran\n", "{{stepName}}-ran.txt");
                const step = b.step("{{stepName}}", "Test step of ZigVS.Tests");
                step.dependOn(&marker.step);
            }

            """;

        internal const string BuildZigWithCleanStepDeletingZigCache = """
            const std = @import("std");

            pub fn build(b: *std.Build) void {
                const target = b.standardTargetOptions(.{});
                const optimize = b.standardOptimizeOption(.{});
                const exe = b.addExecutable(.{
                    .name = "game",
                    .root_module = b.createModule(.{
                        .root_source_file = b.path("src/main.zig"),
                        .target = target,
                        .optimize = optimize,
                    }),
                });
                b.installArtifact(exe);

                const delete_cache = b.addSystemCommand(&.{ "cmd.exe", "/d", "/c", "rd /s /q .zig-cache" });
                const clean = b.step("clean", "Delete .zig-cache");
                clean.dependOn(&delete_cache.step);
            }

            """;

        internal static TestProject CreateBuiltProject(string buildZig, string projectFolder = "project")
        {
            TestProject project = TestProject.Create(projectFolder);
            project.WriteBuildZig(buildZig);
            foreach (FolderModeConfiguration configuration in new[] { Debug, Fast })
            {
                project.CreateOutputFile(configuration, "game.exe");
                project.CreateOutputFile(configuration, "game.pdb");
            }

            project.CreateEmptyFile(StaleCacheFile(project));
            return project;
        }

        internal static string StaleCacheFile(TestProject project) =>
            Path.Combine(project.IntermediateDirectory, "o", "0123456789abcdef0123456789abcdef", "game.obj");

        internal static string CacheFileOfOlderVersion(TestProject project, FolderModeConfiguration configuration) =>
            Path.Combine(project.IntermediateDirectory, configuration.DirectoryName, "o", "0123456789abcdef0123456789abcdef", "game.obj");

        internal static FolderModeCleanCommandRequest Request(TestProject project, string configuredStep, string buildStep = "", FolderModeConfiguration? configuration = null)
        {
            FolderModeConfiguration requested = configuration ?? Debug;
            return new FolderModeCleanCommandRequest
            {
                ZigExePath = Zig.ExePath,
                Configuration = requested,
                IntermediateDirectory = project.IntermediateDirectory,
                OutputDirectory = project.OutputDirectory(requested),
                ConfiguredStep = configuredStep,
                BuildStep = buildStep
            };
        }

        internal static async Task<ProcessRunResult> RunAsync(TestProject project, ProcessCommand command, string what)
        {
            try
            {
                ProcessRunResult result = await TestAssert.CompletesWithinAsync(TimeSpan.FromMinutes(4), () => new ProcessRunner().RunAsync(new ProcessRunRequest
                {
                    FileName = command.FileName,
                    Arguments = command.Arguments,
                    WorkingDirectory = project.Directory,
                    Timeout = TimeSpan.FromMinutes(4)
                }, CancellationToken.None), what);
                string text = result.StandardOutput + result.StandardError;
                TestAssert.DoesNotContain(text, "CLIXML", "PowerShell serialized a stream instead of writing text." + Describe(result));
                TestAssert.DoesNotContain(text, "<Objs", "PowerShell serialized a stream instead of writing text." + Describe(result));
                return result;
            }
            finally
            {
                string cleanCache = FolderModeScript.ProjectCleanCacheDirectory(project.IntermediateDirectory);
                try
                {
                    if (Directory.Exists(cleanCache))
                    {
                        Directory.Delete(cleanCache, recursive: true);
                    }
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        }

        internal static string Describe(ProcessRunResult result) =>
            $"{Environment.NewLine}Exit code: {result.ExitCode}{Environment.NewLine}stdout:{Environment.NewLine}{result.StandardOutput}{Environment.NewLine}stderr:{Environment.NewLine}{result.StandardError}";
    }
}
