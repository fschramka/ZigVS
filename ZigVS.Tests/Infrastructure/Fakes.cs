namespace ZigVS.Tests.Infrastructure
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using ZigVS.CoreCompatibility;

    /// <summary>Collects what ZigVS would write to the Output window.</summary>
    internal sealed class RecordingOutput : IDiagnosticOutput
    {
        readonly List<string> m_Lines = new List<string>();

        public IReadOnlyList<string> Lines
        {
            get { lock (m_Lines) { return m_Lines.ToArray(); } }
        }

        public string Text => string.Join(Environment.NewLine, Lines);

        public void WriteLine(string message)
        {
            lock (m_Lines)
            {
                m_Lines.Add(message);
            }
        }
    }

    /// <summary>Process runner whose answers the test decides; records every request.</summary>
    internal sealed class FakeProcessRunner : IProcessRunner
    {
        readonly Func<ProcessRunRequest, Task<ProcessRunResult>> m_Handler;
        readonly List<ProcessRunRequest> m_Requests = new List<ProcessRunRequest>();

        internal FakeProcessRunner(Func<ProcessRunRequest, Task<ProcessRunResult>> handler)
        {
            m_Handler = handler;
        }

        internal FakeProcessRunner(Func<ProcessRunRequest, ProcessRunResult> handler)
            : this(request => Task.FromResult(handler(request)))
        {
        }

        public IReadOnlyList<ProcessRunRequest> Requests
        {
            get { lock (m_Requests) { return m_Requests.ToArray(); } }
        }

        public Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken)
        {
            lock (m_Requests)
            {
                m_Requests.Add(request);
            }

            return m_Handler(request);
        }

        internal IEnumerable<ProcessRunRequest> RequestsFor(string fileName) =>
            Requests.Where(r => string.Equals(r.FileName, fileName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Output name capturer that returns a fixed result.</summary>
    internal sealed class FakeOutputNameCapturer : IOutputNameCapturer
    {
        readonly OutputNameCaptureResult m_Result;

        internal FakeOutputNameCapturer(OutputNameCaptureResult result)
        {
            m_Result = result;
        }

        public Task<OutputNameCaptureResult> CaptureAsync(OutputNameCaptureRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(m_Result);
    }
}
