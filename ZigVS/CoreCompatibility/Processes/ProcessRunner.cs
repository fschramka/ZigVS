namespace ZigVS.CoreCompatibility.Processes
{
    using System;
    using System.Diagnostics;
    using System.IO;
    using System.Text;
    using System.Threading;
    using System.Threading.Tasks;

    internal sealed class ProcessRunner : IProcessRunner
    {
        static readonly TimeSpan s_StreamDrainTimeout = TimeSpan.FromSeconds(5);

        public async Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            cancellationToken.ThrowIfCancellationRequested();

            using (var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = request.FileName,
                    Arguments = request.Arguments,
                    WorkingDirectory = request.WorkingDirectory,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                },
                EnableRaisingEvents = true
            })
            {
                if (request.Environment != null)
                {
                    foreach (var variable in request.Environment)
                    {
                        process.StartInfo.EnvironmentVariables[variable.Key] = variable.Value;
                    }
                }

                var exited = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                process.Exited += (sender, e) => exited.TrySetResult(true);

                process.Start();
                Task<string> standardOutput = ReadLinesAsync(process.StandardOutput, request.OutputLine);
                Task<string> standardError = ReadLinesAsync(process.StandardError, request.OutputLine);

                bool timedOut = false;
                using (var timeout = new CancellationTokenSource())
                using (var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token))
                {
                    if (request.Timeout.HasValue)
                    {
                        timeout.CancelAfter(request.Timeout.Value);
                    }

                    var stopped = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    using (stop.Token.Register(() => stopped.TrySetResult(true)))
                    {
                        if (await Task.WhenAny(exited.Task, stopped.Task).ConfigureAwait(false) != exited.Task)
                        {
                            timedOut = timeout.IsCancellationRequested;
                            KillProcessTree(process);
                        }
                    }
                }

                await Task.WhenAny(Task.WhenAll(standardOutput, standardError), Task.Delay(s_StreamDrainTimeout)).ConfigureAwait(false);
                process.WaitForExit(1000);

                if (!timedOut)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                string standardOutputText = standardOutput.Status == TaskStatus.RanToCompletion
                    ? await standardOutput.ConfigureAwait(false)
                    : string.Empty;
                string standardErrorText = standardError.Status == TaskStatus.RanToCompletion
                    ? await standardError.ConfigureAwait(false)
                    : string.Empty;

                return new ProcessRunResult
                {
                    ExitCode = process.HasExited ? process.ExitCode : -1,
                    StandardOutput = standardOutputText,
                    StandardError = standardErrorText,
                    TimedOut = timedOut
                };
            }
        }

        static async Task<string> ReadLinesAsync(StreamReader reader, Action<string>? outputLine)
        {
            var text = new StringBuilder();
            string? line;
            while ((line = await reader.ReadLineAsync().ConfigureAwait(false)) != null)
            {
                text.AppendLine(line);
                outputLine?.Invoke(line);
            }

            return text.ToString();
        }

        static void KillProcessTree(Process process)
        {
            try
            {
                if (process.HasExited)
                {
                    return;
                }

                using (var taskkill = Process.Start(new ProcessStartInfo
                {
                    FileName = Path.Combine(Environment.SystemDirectory, "taskkill.exe"),
                    Arguments = "/T /F /PID " + process.Id,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }))
                {
                    taskkill?.WaitForExit(10000);
                }
            }
            catch (Exception)
            {
            }

            try
            {
                if (!process.HasExited)
                {
                    process.Kill();
                }
            }
            catch (Exception)
            {
            }
        }
    }
}
