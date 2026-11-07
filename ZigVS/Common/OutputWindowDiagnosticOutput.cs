namespace ZigVS.Common
{
    using System;
    using ZigVS.CoreCompatibility;

    internal sealed class OutputWindowDiagnosticOutput : IDiagnosticOutput
    {
        public void WriteLine(string message)
        {
            OutputWindowPane.OutputString(message + Environment.NewLine);
        }
    }
}
