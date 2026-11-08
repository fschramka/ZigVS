namespace ZigVS.CoreCompatibility.Build
{
    using System;
    using System.IO;
    using System.Linq;
    using System.Security.Cryptography;
    using System.Text;

    internal static class FolderModeScript
    {
        internal static string PowerShellPath =>
            Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");

        internal static ProcessCommand Command(string script)
        {
            return new ProcessCommand
            {
                FileName = PowerShellPath,
                Arguments = "-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " +
                            Convert.ToBase64String(Encoding.Unicode.GetBytes(script))
            };
        }

        internal static string Prelude(FolderModeCleanCommandRequest request)
        {
            string[] configurationArguments = FolderModeBuildArguments.ConfigurationArgumentList(
                request.Configuration, request.IntermediateDirectory, request.OutputDirectory);
            string[] projectCleanArguments = FolderModeBuildArguments.ConfigurationArgumentList(
                request.Configuration, ProjectCleanCacheDirectory(request.IntermediateDirectory), request.OutputDirectory);

            var script = new StringBuilder();
            script.AppendLine("$ProgressPreference = 'SilentlyContinue'");
            script.AppendLine("$zig = " + Literal(request.ZigExePath));
            script.AppendLine("$configurationArguments = " + ArrayLiteral(configurationArguments));
            script.AppendLine("$projectCleanArguments = " + ArrayLiteral(projectCleanArguments));
            script.AppendLine("$verboseArguments = " + ArrayLiteral(request.Verbose ? new[] { FolderModeBuildArguments.VerboseArgument } : new string[0]));
            script.AppendLine("$directories = " + ArrayLiteral(new[] { request.OutputDirectory, request.IntermediateDirectory }));
            script.AppendLine("$cmd = Join-Path ([Environment]::SystemDirectory) 'cmd.exe'");
            script.Append(@"
function Remove-ZigVSDirectory([string] $Path) {
    $env:ZIGVS_CLEAN_DIRECTORY = if ($Path.StartsWith('\\')) { '\\?\UNC\' + $Path.Substring(2) } else { '\\?\' + $Path }
    for ($attempt = 1; $attempt -le 5; $attempt++) {
        if (-not [System.IO.Directory]::Exists($Path)) { return $true }
        & $cmd /d /s /c 'rd /s /q ""%ZIGVS_CLEAN_DIRECTORY%""' 2>$null | Out-Null
        if (-not [System.IO.Directory]::Exists($Path)) { return $true }
        Start-Sleep -Milliseconds 500
    }
    return $false
}

function Invoke-ZigVSAutomaticClean {
    $steps = & $zig build -l @configurationArguments
    if ($LASTEXITCODE -eq 0 -and ($steps | Where-Object { $_ -match '^  clean( |$)' })) {
        [Console]::Out.WriteLine('Running the clean step of build.zig.')
        & $zig build clean @verboseArguments @projectCleanArguments | Out-Host
        return $LASTEXITCODE
    }

    $failed = $false
    foreach ($directory in $directories) {
        [Console]::Out.WriteLine(""Deleting '$directory'."")
        if (-not (Remove-ZigVSDirectory $directory)) {
            [Console]::Error.WriteLine(""error: Clean could not delete '$directory'. A file in it is in use; close the program that uses it (e.g. the running exe, Explorer, a terminal in that folder) and try again."")
            $failed = $true
        }
    }
    if ($failed) { return 1 }
    return 0
}

function Invoke-ZigVSStep([string[]] $Step) {
    & $zig build @Step @verboseArguments @configurationArguments | Out-Host
    return $LASTEXITCODE
}
");
            return script.ToString();
        }

        internal static string ProjectCleanCacheDirectory(string intermediateDirectory)
        {
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(intermediateDirectory.ToUpperInvariant()));
                string id = string.Concat(hash.Take(8).Select(b => b.ToString("x2")));
                return Path.Combine(Path.GetTempPath(), "ZigVS", "clean-cache", id);
            }
        }

        internal static string StepArray(string step)
        {
            return ArrayLiteral((step ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        }

        static string ArrayLiteral(string[] values)
        {
            return "@(" + string.Join(", ", values.Select(Literal)) + ")";
        }

        internal static string Literal(string value)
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
