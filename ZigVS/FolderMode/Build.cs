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
    using ZigVS.CoreCompatibility;
    using ZigVS.CoreCompatibility.Build;
    using System.IO;
    using System.Threading.Tasks;

#nullable enable
#pragma warning disable VSTHRD002
    public class Build
    {
        internal static FolderModeConfiguration GetActiveConfiguration(string? i_workspaceRootString)
        {
            return FolderModeConfigurationStore.Load(i_workspaceRootString).Active;
        }

        internal static async Task<ProcessCommand?> CreateCommandAsync(
            FolderModeOperation i_Operation, string i_workingDirectoryString, FolderModeConfiguration i_Configuration)
        {
            var l_GeneralOptions = await GeneralOptions.GetLiveInstanceAsync();
            var l_FolderModeOptions = await FolderModeOptions.GetLiveInstanceAsync();
            if (l_GeneralOptions == null || l_FolderModeOptions == null)
            {
                return null;
            }

            ToolchainProbeResult l_ZigProbe = CoreServices.ToolchainProbe.Probe(new ToolchainProbeRequest
            {
                Label = "Global zig.exe",
                RawValue = l_GeneralOptions.ToolPath,
                ExpandedValue = l_GeneralOptions.ToolPathExpanded,
                DefaultFileName = Parameter.c_compilerFileName
            });

            string l_buildToolPath = !string.IsNullOrWhiteSpace(l_ZigProbe.ResolvedPath)
                ? l_ZigProbe.ResolvedPath!
                : l_GeneralOptions.ToolPathExpanded;

            if (i_Operation == FolderModeOperation.Build)
            {
                return new ProcessCommand
                {
                    FileName = l_buildToolPath,
                    Arguments = CreateBuildArguments(i_workingDirectoryString, i_Configuration, l_FolderModeOptions.BuildCommand_build, l_FolderModeOptions.VerboseCompilerOutput)
                };
            }

            var l_CleanRequest = new FolderModeCleanCommandRequest
            {
                ZigExePath = l_buildToolPath,
                Configuration = i_Configuration,
                IntermediateDirectory = GetIntermediatePath(i_workingDirectoryString, i_Configuration),
                OutputDirectory = GetOutputPath(i_workingDirectoryString, i_Configuration),
                ConfiguredStep = l_FolderModeOptions.BuildCommand_clean,
                BuildStep = l_FolderModeOptions.BuildCommand_build,
                Verbose = l_FolderModeOptions.VerboseCompilerOutput
            };

            return i_Operation == FolderModeOperation.Clean
                ? FolderModeCleanCommand.Create(l_CleanRequest)
                : FolderModeRebuildCommand.Create(l_CleanRequest);
        }

        internal static string CreateBuildArguments(
            string i_workingDirectoryString, FolderModeConfiguration i_Configuration, string i_commandString = "", bool i_verbose = false)
        {
            return FolderModeBuildArguments.Create(
                i_Configuration,
                GetIntermediatePath(i_workingDirectoryString, i_Configuration),
                GetOutputPath(i_workingDirectoryString, i_Configuration),
                i_commandString,
                i_verbose);
        }

        internal static string GetIntermediatePath(string i_workingDirectoryString, FolderModeConfiguration i_Configuration)
        {
            string r_IntermediatePath = "";
            var l_FolderModeOptions = FolderModeOptions.GetLiveInstanceAsync().Result;
            if (l_FolderModeOptions != null)
            {
                r_IntermediatePath = Path.Combine(
                    i_workingDirectoryString,
                    l_FolderModeOptions.IntermediateDirectoryName,
                    i_Configuration.DirectoryName);
            }
            return r_IntermediatePath;
        }

        internal static string GetOutputPath(string i_workingDirectoryString, FolderModeConfiguration i_Configuration)
        {
            string r_OutputPath = "";
            var l_FolderModeOptions = FolderModeOptions.GetLiveInstanceAsync().Result;
            if (l_FolderModeOptions != null)
            {
                r_OutputPath = Path.Combine(
                    i_workingDirectoryString,
                    l_FolderModeOptions.OutputDirectoryName,
                    i_Configuration.DirectoryName);
            }
            return r_OutputPath;
        }
    }
#pragma warning restore VSTHRD002
}