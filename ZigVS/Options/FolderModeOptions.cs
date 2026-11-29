/********************************************************************************************
Copyright(c) 2023 LuckyStar Studio LLC
All rights reserved.

Microsoft Public License (Ms-PL)

This license governs use of the accompanying software. If you use the software, you
accept this license. If you do not accept the license, do not use the software.

1. Definitions
The terms "reproduce," "reproduction," "derivative works," and "distribution" have the
same meaning here as under U.S. copyright law.
A "contribution" is the original software, or any additions or changes to the software.
A "contributor" is any person that distributes its contribution under this license.
"Licensed patents" are a contributor's patent claims that read directly on its contribution.

2. Grant of Rights
(A) Copyright Grant- Subject to the terms of this license, including the license conditions
and limitations in section 3, each contributor grants you a non-exclusive, worldwide,
royalty-free copyright license to reproduce its contribution, prepare derivative works of
its contribution, and distribute its contribution or any derivative works that you create.
(B) Patent Grant- Subject to the terms of this license, including the license conditions
and limitations in section 3, each contributor grants you a non-exclusive, worldwide,
royalty-free license under its licensed patents to make, have made, use, sell, offer for
sale, import, and/or otherwise dispose of its contribution in the software or derivative
works of the contribution in the software.

3. Conditions and Limitations
(A) No Trademark License- This license does not grant you rights to use any contributors'
name, logo, or trademarks.
(B) If you bring a patent claim against any contributor over patents that you claim are
infringed by the software, your patent license from such contributor to the software ends
automatically.
(C) If you distribute any portion of the software, you must retain all copyright, patent,
trademark, and attribution notices that are present in the software.
(D) If you distribute any portion of the software in source code form, you may do so only
under this license by including a complete copy of this license with your distribution.
If you distribute any portion of the software in compiled or object code form, you may only
do so under a license that complies with this license.
(E) The software is licensed "as-is." You bear the risk of using it.The contributors give
no express warranties, guarantees, or conditions. You may have additional consumer rights
under your local laws which this license cannot change. To the extent permitted under your
local laws, the contributors exclude the implied warranties of merchantability, fitness for
a particular purpose and non-infringement.

********************************************************************************************/

namespace ZigVS
{
    using System.ComponentModel;

    internal class FolderModeOptions : BaseOptionModel<FolderModeOptions>
    {
        [Category("1) Build File")]
        [DisplayName("Build File name")]
        [Description("The description of the property")]
        [DefaultValue(Parameter.c_buildFileName)]
        public string BuildFileName { get; set; } = Parameter.c_buildFileName;

        [Category("2) Command")]
        [DisplayName("Build")]
        [Description("Build Command")]
        [DefaultValue("")]
        public string BuildCommand_build { get; set; } = "";

        [Category("2) Command")]
        [DisplayName("Clean")]
        [Description("Step that Build > Clean runs (zig build <step>). Empty = automatic: run the 'clean' step of build.zig if it has one, otherwise delete zig-out\\<platform>-<configuration> and the whole intermediate directory (.zig-cache), which all configurations share. 'uninstall' (the old default) also means automatic.")]
        [DefaultValue("")]
        public string BuildCommand_clean { get; set; } = "";

        [Category("2) Command")]
        [DisplayName("Use verbose compiler output")]
        [Description("Pass --verbose to zig build: the Build output shows every command zig runs.")]
        [DefaultValue(false)]
        public bool VerboseCompilerOutput { get; set; } = false;

        [Category("3) Directory")]
        [DisplayName("Intermediate Directory Name")]
        [Description("Name of zig's cache folder in the project folder, passed as --cache-dir and shared by all configurations. With the default .zig-cache, Visual Studio and 'zig build' on the command line use the same cache. The automatic Clean deletes this folder.")]
        [DefaultValue("int")]
        public string IntermediateDirectoryName { get; set; } = ".zig-cache";

        [Category("3) Directory")]
        [DisplayName("Output Directory Name")]
        [Description("Output Directory Name.")]
        [DefaultValue("out")]
        public string OutputDirectoryName { get; set; } = "zig-out";

        [Category("3) Directory")]
        [DisplayName("Package Directory Name")]
        [Description("Package Directory Name.")]
        [DefaultValue("lib")]
        public string PackageDirectoryName { get; set; } = "lib";

        [Category("4) Pre Debug")]
        [DisplayName("Pre Debug Command")]
        [Description("This command will be executed before the debugger launches. It is useful for copying the output files to the target platform.")]
        [DefaultValue("")]
        public string PreDebugCommand { get; set; } = "";

        [Browsable(false)]
        public string PreDebugCommandExpanded => EnvExpander.Expand(PreDebugCommand);

        [Category("4) Pre Debug")]
        [DisplayName("Pre Debug Command Arguments")]
        [Description("Arguments for Pre Debug Command.")]
        [DefaultValue("")]
        public string PreDebugCommandArguments { get; set; } = "";

        [Category("5) Debug")]
        [DisplayName(" Debug Engine")]
        [Description("MIEngine supports WSL,Docker,SSH / Linux,Android,iOS,macOS.")]
        [DefaultValue(DebugEngine.WindowsNative)]
        [TypeConverter(typeof(EnumConverter))]
        public DebugEngine DebugEngine { get; set; } = DebugEngine.WindowsNative;

        [Category("5) Debug")]
        [DisplayName(" MIEngine launch Options file name")]
        [Description("MIEngine requires a json/xml file to set options")]
        [DefaultValue("LaunchOptions.xml")]
        public string LaunchOptionFileName { get; set; } = "LaunchOptions.xml";

        [Category("5) Debug")]
        [DisplayName("Command Arguments")]
        [Description("The command line arguments to path to the application")]
        [DefaultValue("")]
        public string Arguments { get; set; } = "";

        [Category("5) Debug")]
        [DisplayName("Redirect stdout to Output window")]
        [Description("True: the program's stdout and stderr go to the Output window. False: a console program writes to its own console window.")]
        [DefaultValue(false)]
        public bool RedirectStdoutToOutputWindow { get; set; } = false;

        [Category("5) Debug")]
        [DisplayName("Debug artifact")]
        [Description("Name of the executable to debug when build.zig installs several (its .name in build.zig, e.g. 'level-editor'). Empty, or not installed by a project: the one the 'run' step runs, otherwise the first installed one.")]
        [DefaultValue("")]
        public string DebugArtifactName { get; set; } = "";

        [Category("5) Debug")]
        [DisplayName("Output name capturer")]
        [Description("Complete zig program that ZigVS runs with 'zig run' to find the executable to debug. It runs 'zig build --print-configuration-path' with the arguments of the build, reads that configuration and prints the installed path of the executable as the last line of stdout. Written for zig " + CoreCompatibility.Build.OutputNameCapturerCode.TargetZigVersion + ".")]
        [DefaultValue(CoreCompatibility.Build.OutputNameCapturerCode.Default)]
        public string OutputNameCapturer { get; set; } = CoreCompatibility.Build.OutputNameCapturerCode.Default;
    }

    public enum DebugEngine
    {
        WindowsNative,
        MIEngine
    }
}
