namespace ZigVS.CoreCompatibility.Build
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    internal sealed class FolderModeBuildRunner
    {
        internal const int StartPercent = 10;
        internal const int RunningLimitPercent = 90;
        internal const int CompletePercent = 100;

        readonly IProcessRunner m_ProcessRunner;
        readonly IDiagnosticOutput m_Output;
        readonly IBuildProgress m_Progress;
        readonly Func<DateTime> m_Now;

        internal FolderModeBuildRunner(IProcessRunner processRunner, IDiagnosticOutput output, IBuildProgress progress)
            : this(processRunner, output, progress, () => DateTime.Now)
        {
        }

        internal FolderModeBuildRunner(IProcessRunner processRunner, IDiagnosticOutput output, IBuildProgress progress, Func<DateTime> now)
        {
            m_ProcessRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
            m_Output = output ?? throw new ArgumentNullException(nameof(output));
            m_Progress = progress ?? throw new ArgumentNullException(nameof(progress));
            m_Now = now ?? throw new ArgumentNullException(nameof(now));
        }

        public async Task<FolderModeBuildResult> RunAsync(FolderModeBuildRequest request, CancellationToken cancellationToken)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            string operation = request.Operation.ToString();
            DateTime started = m_Now();
            m_Output.WriteLine($"{operation} started at {Time(started)}...");
            m_Output.WriteLine($"------ {operation} started: {request.BuildFilePath}, Configuration: {request.Configuration} ------");
            var result = new FolderModeBuildResult();
            var diagnostics = new List<ZigDiagnostic>();
            var commandDirectories = new List<string>();

            using (var stopProgress = new CancellationTokenSource())
            {
                await m_Progress.ReportAsync(StartPercent).ConfigureAwait(false);
                Task advanceProgress = AdvanceProgressAsync(request.ProgressInterval, stopProgress.Token);
                try
                {
                    ProcessRunResult run = await m_ProcessRunner.RunAsync(new ProcessRunRequest
                    {
                        FileName = request.Command.FileName,
                        Arguments = request.Command.Arguments,
                        WorkingDirectory = request.WorkingDirectory,
                        OutputLine = line =>
                        {
                            m_Output.WriteLine(line);
                            string? commandDirectory = ZigDiagnosticParser.ParseCommandDirectory(line);
                            if (commandDirectory != null)
                            {
                                lock (diagnostics)
                                {
                                    commandDirectories.Add(commandDirectory);
                                }
                            }

                            ZigDiagnostic? diagnostic = ZigDiagnosticParser.Parse(line, request.WorkingDirectory);
                            if (diagnostic != null)
                            {
                                lock (diagnostics)
                                {
                                    diagnostics.Add(diagnostic);
                                }
                            }
                        }
                    }, cancellationToken).ConfigureAwait(false);

                    result.ExitCode = run.ExitCode;
                    result.Success = run.ExitCode == 0;
                    if (!result.Success)
                    {
                        m_Output.WriteLine($"{operation} failed: exit code {run.ExitCode}.");
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    result.Canceled = true;
                    m_Output.WriteLine($"{operation} canceled.");
                }
                catch (Exception e)
                {
                    m_Output.WriteLine($"{operation} failed: {e.Message}");
                }
                finally
                {
                    stopProgress.Cancel();
                    await advanceProgress.ConfigureAwait(false);
                    if (result.Success)
                    {
                        await m_Progress.ReportAsync(CompletePercent).ConfigureAwait(false);
                    }

                    await m_Progress.CompleteAsync().ConfigureAwait(false);
                }
            }

            lock (diagnostics)
            {
                result.Diagnostics = ZigDiagnosticPaths.Resolve(diagnostics, request.WorkingDirectory, commandDirectories, File.Exists)
                    .GroupBy(d => (d.Severity, d.File, d.Line, d.Column, d.Message))
                    .Select(g => g.First())
                    .ToArray();
            }

            DateTime completed = m_Now();
            m_Output.WriteLine($"========== {operation} completed at {Time(completed)} and took {Duration(completed - started)} ==========");
            return result;
        }

        static string Time(DateTime time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

        internal static string Duration(TimeSpan duration)
        {
            if (duration < TimeSpan.FromMinutes(1))
            {
                return duration.TotalSeconds.ToString("00.000", CultureInfo.InvariantCulture) + " seconds";
            }

            if (duration < TimeSpan.FromHours(1))
            {
                return duration.ToString(@"mm\:ss", CultureInfo.InvariantCulture) + " minutes";
            }

            return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00} hours", (int)duration.TotalHours, duration.Minutes, duration.Seconds);
        }

        async Task AdvanceProgressAsync(TimeSpan interval, CancellationToken stop)
        {
            int percent = StartPercent;
            while (percent < RunningLimitPercent)
            {
                try
                {
                    await Task.Delay(interval, stop).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    return;
                }

                percent = Math.Min(RunningLimitPercent, percent + Math.Max(1, (RunningLimitPercent - percent) / 10));
                await m_Progress.ReportAsync(percent).ConfigureAwait(false);
            }
        }
    }
}
