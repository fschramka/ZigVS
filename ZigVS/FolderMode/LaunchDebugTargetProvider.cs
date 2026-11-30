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
    using Microsoft.VisualStudio.Shell;
    using Microsoft.VisualStudio.Shell.Interop;
    using Microsoft.VisualStudio.Threading;
    using Microsoft.VisualStudio.Workspace;
    using Microsoft.VisualStudio.Workspace.Debug;
    using System;
    using System.Diagnostics;
    using System.IO;
    using System.Threading.Tasks;
    using static Microsoft.VisualStudio.VSConstants;

    [ExportLaunchDebugTarget(
        LaunchDebugTargetProviderOptions.IsRuntimeSupportContext,
        c_GuidString,
        new[] { Parameter.c_windowsExecutableFileExtension },
        ProviderPriority.Lowest)]
    public sealed class LaunchDebugTargetProvider : ILaunchDebugTargetProvider
    {
        const string c_GuidString = "{C5C91049-C77B-45D1-AA91-77F19F341D39}";

        public void LaunchDebugTarget(
            IWorkspace i_IWorkspace,
            IServiceProvider i_IServiceProvider,
            DebugLaunchActionContext i_DebugLaunchActionContext)
        {
            bool l_noDebug = i_DebugLaunchActionContext.LaunchConfiguration.GetValue<bool>(LaunchConfigurationConstants.NoDebugKey, false);
            Common.ZigVSThreadHelper.JoinableTaskFactory.RunAsync(async () =>
            {
                await TaskScheduler.Default;
                if (!ZigWorkspaceProbe.HasBuildFile(i_IWorkspace.Location))
                {
                    Common.OutputWindowPane.OutputString("ZigVS did not launch: no build.zig in the folder root or one level below it." + Environment.NewLine);
                    return;
                }

                await ExecutePreDebugCommandAsync(i_IWorkspace.Location);
                await LaunchDebuggerAsync(i_IWorkspace, i_IServiceProvider, i_DebugLaunchActionContext, l_noDebug);
            }).FileAndForget("zigvs/foldermode/launchdebugtarget");
        }

        private static async Task<string> ExecutePreDebugCommandAsync(string i_WorkingDirectoryString)
        {
            try
            {
                var l_FolderModeOptions = await FolderModeOptions.GetLiveInstanceAsync();
                if (!string.IsNullOrEmpty(l_FolderModeOptions.PreDebugCommandExpanded))
                {
                    ProcessStartInfo startInfo = new ProcessStartInfo
                    {
                        FileName = l_FolderModeOptions.PreDebugCommandExpanded,
                        Arguments = l_FolderModeOptions.PreDebugCommandArguments,
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        CreateNoWindow = true,
                        WorkingDirectory = i_WorkingDirectoryString
                    };

                    try
                    {
                        using (Process process = new Process { StartInfo = startInfo })
                        {
                            process.Start();
                            process.WaitForExit();
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"error: {ex.Message}");
                    }
                }
            }
            catch { }
            return "";
        }

        private static async Task LaunchDebuggerAsync(
            IWorkspace i_IWorkspace,
            IServiceProvider i_IServiceProvider,
            DebugLaunchActionContext i_DebugLaunchActionContext,
            bool i_noDebug)
        {
            try
            {
                var l_ProjectConfigurationService = i_IWorkspace.GetService<IProjectConfigurationService>();
                if (l_ProjectConfigurationService != null)
                {
                    var l_absoluteTargetPath = i_DebugLaunchActionContext.LaunchConfiguration["target"]?.ToString();
                    if (l_absoluteTargetPath is null)
                    {
                        Common.OutputWindowPane.OutputString("Could not get ZigVS launch config." + Environment.NewLine);
                        return;
                    }
                    
                    string l_locationPath = Path.GetDirectoryName(l_absoluteTargetPath);
                    string l_workspacePath = i_IWorkspace.Location;
                    FolderModeConfiguration l_Configuration = Build.GetActiveConfiguration(l_workspacePath);

                    string l_intPath = Build.GetIntermediatePath(l_locationPath);
                    string l_outPath = Build.GetOutputPath(l_locationPath, l_Configuration);

                    var l_GeneralOptions = await GeneralOptions.GetLiveInstanceAsync();
                    if (l_GeneralOptions == null)
                    {
                        Common.OutputWindowPane.OutputString("Could not load ZigVS general options." + Environment.NewLine);
                        return;
                    }

                    ToolchainProbeResult l_ZigProbe = CoreServices.ToolchainProbe.Probe(new ToolchainProbeRequest
                    {
                        Label = "Global zig.exe",
                        RawValue = l_GeneralOptions.ToolPath,
                        ExpandedValue = l_GeneralOptions.ToolPathExpanded,
                        DefaultFileName = Parameter.c_compilerFileName
                    });

                    if (string.IsNullOrWhiteSpace(l_ZigProbe.ResolvedPath))
                    {
                        Common.OutputWindowPane.OutputString("Could not resolve zig.exe for debug launch." + Environment.NewLine);
                        Common.OutputWindowPane.OutputString(l_ZigProbe.PathMessage + Environment.NewLine);
                        return;
                    }

                    var l_FolderModeOptions = await FolderModeOptions.GetLiveInstanceAsync();
                    if (l_FolderModeOptions == null)
                    {
                        Common.OutputWindowPane.OutputString("Could not load ZigVS folder mode options." + Environment.NewLine);
                        return;
                    }

                    BuildArtifactResolutionResult l_ArtifactResolution = await CoreServices.BuildArtifactResolver.ResolveAsync(new BuildArtifactResolutionRequest
                    {
                        BuildFilePath = l_absoluteTargetPath,
                        IntermediateDirectory = l_intPath,
                        OutputDirectory = l_outPath,
                        WorkingDirectory = l_locationPath,
                        Configuration = l_Configuration,
                        FallbackExecutableBaseName = Path.GetFileName(l_locationPath.TrimEnd(Path.DirectorySeparatorChar)),
                        ExecutableExtension = Parameter.c_windowsExecutableFileExtension,
                        ResolvedZigExePath = l_ZigProbe.ResolvedPath!,
                        CapturerCode = l_FolderModeOptions.OutputNameCapturer,
                        DebugArtifactName = l_FolderModeOptions.DebugArtifactName
                    }, Common.ZigVSThreadHelper.ShutdownToken);

                    if (!l_ArtifactResolution.Success || string.IsNullOrWhiteSpace(l_ArtifactResolution.ArtifactPath))
                    {
                        Common.OutputWindowPane.OutputString("Could not resolve the debug target executable." + Environment.NewLine);
                        Common.OutputWindowPane.OutputString(l_ArtifactResolution.Message + Environment.NewLine);
                        foreach (string l_AttemptedPath in l_ArtifactResolution.AttemptedPaths)
                        {
                            Common.OutputWindowPane.OutputString("Attempted: " + l_AttemptedPath + Environment.NewLine);
                        }
                        return;
                    }

                    string l_optionString = "";
                    if (l_FolderModeOptions.DebugEngine == DebugEngine.MIEngine)
                    {
                        var l_filePathString = Path.Combine(l_locationPath, l_FolderModeOptions.LaunchOptionFileName);
                        try
                        {
                            l_optionString = File.ReadAllText(l_filePathString);
                        }
                        catch
                        {
                            Common.OutputWindowPane.OutputString("Could not read the file:" + l_filePathString + Environment.NewLine);
                        }
                    }

                    string l_exeString = l_ArtifactResolution.ArtifactPath;
                    string l_argumentsString = l_FolderModeOptions.Arguments;
                    uint l_launchFlags = (uint)(__VSDBGLAUNCHFLAGS.DBGLAUNCH_Silent | __VSDBGLAUNCHFLAGS.DBGLAUNCH_StopDebuggingOnEnd);
                    if (i_noDebug)
                    {
                        l_launchFlags |= (uint)__VSDBGLAUNCHFLAGS.DBGLAUNCH_NoDebug;
                        if (!l_FolderModeOptions.RedirectStdoutToOutputWindow)
                        {
                            l_argumentsString = "/S /C \"\"" + l_exeString + "\" " + l_argumentsString + " & pause\"";
                            l_exeString = Path.Combine(Environment.SystemDirectory, "cmd.exe");
                        }
                    }

                    var l_VsDebugTargetInfo = new VsDebugTargetInfo
                    {
                        dlo = DEBUG_LAUNCH_OPERATION.DLO_CreateProcess,
                        bstrCurDir = Path.GetDirectoryName(l_ArtifactResolution.ArtifactPath) ?? l_outPath,
                        bstrExe = l_exeString,
                        bstrArg = l_argumentsString,
                        bstrEnv = null,
                        /*       env.OverrideProcessEnvironment()
                               .PrependToPathInEnviroment(
                                   package.GetDepsPath(profile),
                                   package.GetTargetPath(profile),
                                   ToolChainServiceExtensions.GetLibPath(),
                                   ToolChainServiceExtensions.GetBinPath()).ToEnvironmentBlock(),*/
                        bstrOptions = l_optionString,
                        bstrPortName = null,
                        bstrMdmRegisteredName = null,
                        bstrRemoteMachine = null,
                        cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<VsDebugTargetInfo>(),
                        grfLaunch = l_launchFlags,
                        fSendStdoutToOutputWindow = l_FolderModeOptions.RedirectStdoutToOutputWindow ? 1 : 0,
                        clsidCustom = l_FolderModeOptions.DebugEngine == DebugEngine.WindowsNative ?
                                DebugEnginesGuids.NativeOnly_guid : Microsoft.VisualStudio.Project.ProjectConfig.GetMIEngineGuid()
                    };

                    await ThreadHelper.JoinableTaskFactory.SwitchToMainThreadAsync();
                    VsShellUtilities.LaunchDebugger(i_IServiceProvider, l_VsDebugTargetInfo);
                }
            }
            catch(Exception e)
            {
                Common.OutputWindowPane.OutputString($"Could not launch debugger. Exception {e.Message}" + Environment.NewLine);
            }
        }

        public bool SupportsContext_back(IWorkspace i_IWorkspace, string i_targetFilePathString)
        {
            bool r_resultBool = false;

            r_resultBool = Path.GetFileName(i_targetFilePathString) == Parameter.c_buildFileName;

            /* Can not use Async in UI thread
                        var l_IIndexWorkspaceService = i_IWorkspace.GetIndexWorkspaceService();
                        var l_dataValuesTask = l_IIndexWorkspaceService.GetFileDataValuesAsync<PropertySettings>(i_targetFilePathString, DebugLaunchActionContext.ContextTypeGuid);
                        var l_FileDataResultEnumerator= l_dataValuesTask.GetAwaiter().GetResult();
                        foreach(var l_FileDataResult in l_FileDataResultEnumerator)
                        {
                            try
                            {
                                var l_PropertySettings = l_FileDataResult.Value as PropertySettings;
                                var l_value = l_PropertySettings.GetValue<string>(LaunchConfigurationConstants.ProjectTargetKey);
                                r_resultBool = l_value == ContentDefinition.c_languageName;
                            }
                            catch
                            {
                            }
                        }
            */
            return r_resultBool;
        }

        public bool SupportsContext(IWorkspace i_IWorkspace, string i_targetFilePathString)
        {
            bool r_resultBool = false;
            if (string.IsNullOrEmpty(i_targetFilePathString) || !File.Exists(i_targetFilePathString))
            {
                return false;
            }

            var l_IIndexWorkspaceService = i_IWorkspace.GetIndexWorkspaceService();
            if (l_IIndexWorkspaceService != null)
            {
                try
                {
                    var l_FileDataResultEnumerator = i_IWorkspace.JTF.Run(() =>
                        l_IIndexWorkspaceService.GetFileDataValuesAsync<PropertySettings>(i_targetFilePathString, DebugLaunchActionContext.ContextTypeGuid));

                    foreach (var l_FileDataResult in l_FileDataResultEnumerator)
                    {
                        var l_PropertySettings = l_FileDataResult.Value as PropertySettings;
                        if (l_PropertySettings != null)
                        {
                            var l_value = l_PropertySettings.GetValue<string>(LaunchConfigurationConstants.ProjectTargetKey);
                            r_resultBool = l_value == Parameter.c_languageName;
                        }
                    }
                }
                catch
                {
                    return false;
                }
            }
            return r_resultBool;
        }
    }
}
