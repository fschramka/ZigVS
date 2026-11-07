namespace ZigVS.CoreCompatibility.Build
{
    using System;
    using System.IO;
    using System.Linq;
    using System.Text;

    /// <summary>
    /// The command behind Build > Clean in folder mode.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Option "Clean" empty (or "uninstall", the old default) = automatic: when the user clicks Clean, run
    /// "zig build clean" if build.zig has a clean step, otherwise delete zig-out\&lt;configuration&gt; and
    /// .zig-cache\&lt;configuration&gt;. Any other value is the step to run, as before.
    /// </para>
    /// <para>
    /// VS asks for the command up front and often, so the decision happens in the command itself, a
    /// PowerShell script passed with -EncodedCommand. The encoding keeps every path intact (&amp;, %, !,
    /// parentheses, spaces) without any shell quoting.
    /// </para>
    /// <para>
    /// Not deleted: zig-out\lib and zig-out\include, which all configurations share.
    /// </para>
    /// </remarks>
    internal static class FolderModeCleanCommand
    {
        /// <summary>The old default of the option; zig 0.16 panics in "zig build uninstall".</summary>
        internal const string LegacyDefaultStep = "uninstall";

        internal static ProcessCommand Create(FolderModeCleanCommandRequest request)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            string step = (request.ConfiguredStep ?? string.Empty).Trim();
            if (step.Length != 0 && !step.Equals(LegacyDefaultStep, StringComparison.OrdinalIgnoreCase))
            {
                return new ProcessCommand
                {
                    FileName = request.ZigExePath,
                    Arguments = FolderModeBuildArguments.Create(request.Configuration, request.IntermediateDirectory, request.OutputDirectory, step)
                };
            }

            string script = CreateAutomaticCleanScript(request);
            return new ProcessCommand
            {
                FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                Arguments = "-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " +
                            Convert.ToBase64String(Encoding.Unicode.GetBytes(script))
            };
        }

        /// <summary>PowerShell 5.1 script of the automatic clean.</summary>
        static string CreateAutomaticCleanScript(FolderModeCleanCommandRequest request)
        {
            string configurationArguments = string.Join(", ",
                FolderModeBuildArguments.ConfigurationArgumentList(request.Configuration, request.IntermediateDirectory, request.OutputDirectory)
                    .Select(Literal));

            var script = new StringBuilder();
            script.AppendLine("$ProgressPreference = 'SilentlyContinue'");
            script.AppendLine("$zig = " + Literal(request.ZigExePath));
            script.AppendLine("$configurationArguments = @(" + configurationArguments + ")");
            script.AppendLine("$directories = @(" + Literal(request.OutputDirectory) + ", " + Literal(request.IntermediateDirectory) + ")");
            script.AppendLine("$cmd = Join-Path ([Environment]::SystemDirectory) 'cmd.exe'");
            script.Append(@"
# 1. build.zig has a clean step: run it. ('zig build -l' lists the steps, indented by two spaces.)
$steps = & $zig build -l @configurationArguments
if ($LASTEXITCODE -eq 0 -and ($steps | Where-Object { $_ -match '^  clean( |$)' })) {
    Write-Output 'Running the clean step of build.zig.'
    & $zig build clean @configurationArguments
    exit $LASTEXITCODE
}

# 2. Otherwise delete the configuration's folders.
function Remove-ZigVSDirectory([string] $Path) {
    # rd with the \\?\ prefix also deletes paths longer than MAX_PATH. The path reaches cmd through an
    # environment variable, so no character in it needs escaping.
    $env:ZIGVS_CLEAN_DIRECTORY = if ($Path.StartsWith('\\')) { '\\?\UNC\' + $Path.Substring(2) } else { '\\?\' + $Path }
    for ($attempt = 1; $attempt -le 5; $attempt++) {
        if (-not [System.IO.Directory]::Exists($Path)) { return $true }
        & $cmd /d /s /c 'rd /s /q ""%ZIGVS_CLEAN_DIRECTORY%""' 2>$null | Out-Null
        if (-not [System.IO.Directory]::Exists($Path)) { return $true }
        # A file is in use (the program is still running, Explorer, antivirus scanning a new exe): retry.
        Start-Sleep -Milliseconds 500
    }
    return $false
}

$failed = $false
foreach ($directory in $directories) {
    Write-Output ""Deleting '$directory'.""
    if (-not (Remove-ZigVSDirectory $directory)) {
        [Console]::Error.WriteLine(""error: Clean could not delete '$directory'. A file in it is in use; close the program that uses it (e.g. the running exe, Explorer, a terminal in that folder) and try again."")
        $failed = $true
    }
}
if ($failed) { exit 1 }
exit 0
");
            return script.ToString();
        }

        /// <summary>
        /// A PowerShell single-quoted string literal. PowerShell treats ' and the typographic single quotes
        /// as quote characters; each is escaped by doubling it.
        /// </summary>
        static string Literal(string value)
        {
            var literal = new StringBuilder("'");
            foreach (char c in value)
            {
                if (c == '\'' || c == '\u2018' || c == '\u2019' || c == '\u201A' || c == '\u201B')
                {
                    literal.Append(c);
                }

                literal.Append(c);
            }

            return literal.Append('\'').ToString();
        }
    }
}
