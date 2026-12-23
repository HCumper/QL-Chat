param([switch]$Demo, [switch]$DebugConsole, [switch]$Qpc, [switch]$OpenRouterFree, [switch]$ConfigureOpenRouter)

$ErrorActionPreference = 'Stop'
try {
    if ($ConfigureOpenRouter) { $OpenRouterFree = $true }
    $shared = Join-Path $PSScriptRoot 'shared'
    $artifacts = if ($OpenRouterFree) { Join-Path $PSScriptRoot 'runtime' } else { 'C:\Source\codex-workspace\artifacts\qlchat' }
    $bridge = Join-Path $artifacts 'windows\QLChat.Bridge.exe'
    if ($OpenRouterFree) {
        [IO.Directory]::CreateDirectory($shared) | Out-Null
        foreach ($file in 'boot', 'qlchat_exe', 'turbo_tk') {
            $destination = Join-Path $shared $file
            if (!(Test-Path -LiteralPath $destination -PathType Leaf)) {
                Copy-Item -LiteralPath (Join-Path $PSScriptRoot "ql\$file") -Destination $destination
            }
        }
    }
    $client = Join-Path $shared 'qlchat_exe'
    $toolkit = Join-Path $shared 'turbo_tk'
    if ($Qpc) {
        $qpcRuntime = Join-Path $artifacts 'qpc'
        $profile = if ($OpenRouterFree) { Join-Path $PSScriptRoot '.qlchat-free' } else { $qpcRuntime }
        $emulator = Join-Path $qpcRuntime 'QPC2.exe'
        $config = Join-Path $profile 'QLChat.ini'
        $disk = Join-Path $profile 'QLChatBoot.win'
        $boot = Join-Path $PSScriptRoot 'ql\qpc_boot.win.gz'
        $emulatorOption = '--qpc'
    } else {
        $config = Join-Path $PSScriptRoot 'QL Chat.QCF'
        $emulator = Join-Path ${env:ProgramFiles(x86)} 'Q-emuLator\QemuLator.exe'
        $boot = Join-Path $shared 'boot'
        $emulatorOption = '--qemulator'
    }
    foreach ($path in @($bridge, $emulator, $boot, $client, $toolkit)) {
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "QL Chat could not find $path." }
    }
    if ($Qpc) {
        $smsqe = Join-Path $qpcRuntime 'smsqe.bin'
        if (!(Test-Path -LiteralPath $smsqe -PathType Leaf)) { throw "QL Chat could not find $smsqe." }
        [IO.Directory]::CreateDirectory($profile) | Out-Null
        if (!(Test-Path -LiteralPath $disk -PathType Leaf)) {
            $compressed = [IO.File]::OpenRead($boot)
            try {
                $image = [IO.Compression.GZipStream]::new($compressed, [IO.Compression.CompressionMode]::Decompress)
                try {
                    $diskData = [IO.MemoryStream]::new()
                    try {
                        $image.CopyTo($diskData)
                        [IO.File]::WriteAllBytes($disk, $diskData.ToArray())
                    } finally { $diskData.Dispose() }
                } finally { $image.Dispose() }
            } finally { $compressed.Dispose() }
        }
        $ini = @"
[General]
ShowDialog=1
NoExitThroughX=0

[Screen]
ColourDepth=0
ResolutionX=512
ResolutionY=256
WindowSizeX=1024
WindowSizeY=512
WindowMode=1
KeepAspectRatio=1

[Emulation]
Memory=32
PowerManagement=1

[Boot]
BootFromFLP=0
BootFromWIN=1

[WIN]
WIN1=$disk
AlwaysRemovable=1

[DOS]
DOS1=$shared\
ConvertFileExtension=0
"@
        if (!(Test-Path -LiteralPath $config -PathType Leaf) -or [IO.File]::ReadAllText($config) -ne $ini) {
            [IO.File]::WriteAllText($config, $ini, [Text.Encoding]::Default)
        }
    } elseif (!(Test-Path -LiteralPath $config -PathType Leaf)) {
        throw "QL Chat could not find $config."
    }

    $start = New-Object System.Diagnostics.ProcessStartInfo
    $start.FileName = $bridge
    $start.WorkingDirectory = $PSScriptRoot
    $start.UseShellExecute = $false
    $start.CreateNoWindow = !$DebugConsole
    $start.RedirectStandardError = !$DebugConsole
    $modeArg = if ($Demo) { ' --demo' } elseif ($OpenRouterFree) { ' --openrouter-free' } else { '' }
    if (!$Demo -and $OpenRouterFree) {
        . (Join-Path $PSScriptRoot 'OpenRouter-Setup.ps1')
        $key = Get-QLChatOpenRouterKey -Configure:$ConfigureOpenRouter
        if ([string]::IsNullOrWhiteSpace($key)) { return }
        $start.EnvironmentVariables.Remove('OPENAI_API_KEY')
        $start.EnvironmentVariables['OPENROUTER_API_KEY'] = $key
    } elseif (!$Demo) {
        . C:\Source\codex-workspace\Use-OpenAI.ps1
    }
    $start.Arguments = '"{0}"{1} {2} "{3}" "{4}"' -f $shared, $modeArg, $emulatorOption, $emulator, $config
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
