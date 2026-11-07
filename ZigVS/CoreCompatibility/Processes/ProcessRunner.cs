namespace ZigVS.CoreCompatibility.Processes
{
    using System;
    using System.Diagnostics;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// Starts a process with redirected stdout/stderr. Both streams are read at the same time (reading one
    /// after the other deadlocks once the child fills the other pipe), and the process is waited for
    /// asynchronously. On timeout or cancellation the whole process tree is killed: "zig build" runs the
    /// build runner as a child, which would otherwise keep running and keep the pipes open.
    /// </summary>
    internal sealed class ProcessRunner : IProcessRunner
    {
        /// <summary>How long to wait for the output streams to close after the process has exited.</summary>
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
                var exited = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                process.Exited += (sender, e) => exited.TrySetResult(true);

                process.Start();
                Task<string> standardOutput = process.StandardOutput.ReadToEndAsync();
                Task<string> standardError = process.StandardError.ReadToEndAsync();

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

                // Exited can fire before the streams reach their end; give them a moment, but don't hang
                // on a grandchild that inherited the pipes.
                await Task.WhenAny(Task.WhenAll(standardOutput, standardError), Task.Delay(s_StreamDrainTimeout)).ConfigureAwait(false);
                process.WaitForExit(1000);

                if (!timedOut)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                return new ProcessRunResult
                {
                    ExitCode = process.HasExited ? process.ExitCode : -1,
                    StandardOutput = ResultOrEmpty(standardOutput),
                    StandardError = ResultOrEmpty(standardError),
                    TimedOut = timedOut
                };
            }
        }

        static string ResultOrEmpty(Task<string> stream)
        {
            return stream.Status == TaskStatus.RanToCompletion ? stream.Result : string.Empty;
        }

        /// <summary>Kills the process and all processes it started (taskkill /T; net48 has no Kill(entireProcessTree)).</summary>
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
                // fall through to Kill()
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
                // already exited or access denied; nothing more to do
            }
        }
    }
}
