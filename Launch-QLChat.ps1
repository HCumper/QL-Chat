param([switch]$Demo, [switch]$DebugConsole)

$ErrorActionPreference = 'Stop'
try {
    $shared = Join-Path $PSScriptRoot 'shared'
    $config = Join-Path $PSScriptRoot 'QL Chat.QCF'
    $emulator = Join-Path ${env:ProgramFiles(x86)} 'Q-emuLator\QemuLator.exe'
    $bridge = 'C:\Source\codex-workspace\artifacts\qlchat\windows\QLChat.Bridge.exe'
    foreach ($path in @($bridge, $emulator, $config, (Join-Path $shared 'boot'), (Join-Path $shared 'qlchat_exe'), (Join-Path $shared 'turbo_tk'))) {
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "QL Chat could not find $path." }
    }

    if (!$Demo) { . C:\Source\codex-workspace\Use-OpenAI.ps1 }

    $start = New-Object System.Diagnostics.ProcessStartInfo
    $start.FileName = $bridge
    $start.WorkingDirectory = $PSScriptRoot
    $start.UseShellExecute = $false
    $start.CreateNoWindow = !$DebugConsole
    $start.RedirectStandardError = !$DebugConsole
    $demoArg = if ($Demo) { ' --demo' } else { '' }
    $start.Arguments = '"{0}"{1} --qemulator "{2}" "{3}"' -f $shared, $demoArg, $emulator, $config
    $process = [Diagnostics.Process]::Start($start)
    try {
        $errors = if (!$DebugConsole) { $process.StandardError.ReadToEnd() }
        $process.WaitForExit()
        if ($process.ExitCode -ne 0) {
            if ([string]::IsNullOrWhiteSpace($errors)) { throw "QL Chat exited with code $($process.ExitCode)." }
            throw $errors.Trim()
        }
    } finally {
        $process.Dispose()
    }
} catch {
    Add-Type -AssemblyName System.Windows.Forms
    [Windows.Forms.MessageBox]::Show($_.Exception.Message, 'QL Chat', 'OK', 'Error') | Out-Null
    exit 1
}
