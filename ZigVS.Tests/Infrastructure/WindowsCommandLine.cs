namespace ZigVS.Tests.Infrastructure
{
    using System;
    using System.ComponentModel;
    using System.Runtime.InteropServices;

    /// <summary>
    /// Splits an argument string the way the started program sees it (Windows' CommandLineToArgvW,
    /// the same rules the C runtime and zig use).
    /// </summary>
    internal static class WindowsCommandLine
    {
        [DllImport("shell32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr CommandLineToArgvW(string lpCmdLine, out int pNumArgs);

        [DllImport("kernel32.dll")]
        static extern IntPtr LocalFree(IntPtr hMem);

        /// <summary>Returns the arguments of <paramref name="arguments"/> (without a program name).</summary>
        internal static string[] Split(string arguments)
        {
            // The first token follows different rules (program name), so put a dummy one in front.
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
