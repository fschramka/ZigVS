namespace ZigVS.Tests.Infrastructure
{
    using System;
    using System.ComponentModel;
    using System.Runtime.InteropServices;

    internal static class WindowsCommandLine
    {
        [DllImport("shell32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr CommandLineToArgvW(string lpCmdLine, out int pNumArgs);

        [DllImport("kernel32.dll")]
        static extern IntPtr LocalFree(IntPtr hMem);

        internal static string[] Split(string arguments)
        {
            IntPtr argv = CommandLineToArgvW("program.exe " + arguments, out int count);
            if (argv == IntPtr.Zero)
            {
                throw new Win32Exception();
            }

            try
            {
                var result = new string[count - 1];
                for (int i = 1; i < count; i++)
                {
                    result[i - 1] = Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv, i * IntPtr.Size))!;
                }

                return result;
            }
            finally
            {
                LocalFree(argv);
            }
        }
    }
}
