namespace ZigVS.Common
{
    using System;
    using ZigVS.CoreCompatibility;

    /// <summary>Writes diagnostics of the VS-free core services to the General pane of the Output window.</summary>
    internal sealed class OutputWindowDiagnosticOutput : IDiagnosticOutput
    {
        public void WriteLine(string message)
        {
            OutputWindowPane.OutputString(message + Environment.NewLine);
        }
    }
}
