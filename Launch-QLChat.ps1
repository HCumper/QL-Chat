param(
    [switch]$Demo, [switch]$DebugConsole, [switch]$Qpc, [switch]$OpenRouterFree,
    [switch]$ConfigureOpenRouter, [switch]$Portable, [switch]$Setup, [switch]$ReplaceKey,
    [string]$EmulatorPath
)

$ErrorActionPreference = 'Stop'
try {
    if ($ConfigureOpenRouter) { $OpenRouterFree = $true }
    $dataDirectory = $PSScriptRoot
    if ($Portable) {
        . (Join-Path $PSScriptRoot 'Portable-Setup.ps1')
        $dataDirectory = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'QLChat'
        if ($env:LOCALAPPDATA) { $dataDirectory = Join-Path $env:LOCALAPPDATA 'QLChat' }
        [IO.Directory]::CreateDirectory($dataDirectory) | Out-Null
        try {
            $launchLock = [IO.File]::Open((Join-Path $dataDirectory 'launcher.lock'), 'OpenOrCreate', 'ReadWrite', 'None')
        } catch [IO.IOException] {
            throw 'QL Chat is already running. Close its emulator before starting another session.'
        }
        $emulator = Select-QLChatEmulator $dataDirectory -Setup:$Setup -EmulatorPath $EmulatorPath
        if (!$emulator) { return }
        $Qpc = [IO.Path]::GetFileName($emulator) -ieq 'QPC2.exe'
    }
    $shared = Join-Path $dataDirectory 'shared'
    $artifacts = if ($Portable -or $OpenRouterFree) { Join-Path $PSScriptRoot 'runtime' } else { 'C:\Source\codex-workspace\artifacts\qlchat' }
    $bridge = Join-Path $artifacts 'windows\QLChat.Bridge.exe'
    if ($Portable -or $OpenRouterFree) {
        [IO.Directory]::CreateDirectory($shared) | Out-Null
        foreach ($file in 'boot', 'qlchat_exe', 'turbo_tk') {
            $destination = Join-Path $shared $file
            $source = Join-Path $PSScriptRoot "ql\$file"
            if ($Portable -or !(Test-Path -LiteralPath $destination -PathType Leaf)) {
                [IO.File]::Copy($source, $destination, $Portable)
            }
        }
    }
    $client = Join-Path $shared 'qlchat_exe'
    $toolkit = Join-Path $shared 'turbo_tk'
    if ($Qpc) {
        $qpcRuntime = Join-Path $artifacts 'qpc'
        $profile = if ($Portable) { Join-Path $dataDirectory 'qpc' } elseif ($OpenRouterFree) { Join-Path $PSScriptRoot '.qlchat-free' } else { $qpcRuntime }
        if (!$Portable) { $emulator = Join-Path $qpcRuntime 'QPC2.exe' }
        $config = Join-Path $profile 'QLChat.ini'
        $disk = Join-Path $profile 'QLChatBoot.win'
        $boot = Join-Path $PSScriptRoot 'ql\qpc_boot.win.gz'
        $emulatorOption = '--qpc'
    } else {
        $config = Join-Path $PSScriptRoot 'QL Chat.QCF'
        $boot = Join-Path $shared 'boot'
        $emulatorOption = '--qemulator'
        if ($Portable) {
            $config = New-QLChatQemuProfile $dataDirectory $emulator $shared $config
        } else {
            $emulator = Join-Path ${env:ProgramFiles(x86)} 'Q-emuLator\QemuLator.exe'
        }
    }
    foreach ($path in @($bridge, $emulator, $boot, $client, $toolkit)) {
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "QL Chat could not find $path." }
    }
    if ($Qpc) {
        $smsqe = Join-Path (Split-Path -Parent $emulator) 'smsqe.bin'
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
        $showDialog = [int](!$Portable)
        $ini = @"
[General]
ShowDialog=$showDialog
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
        $ini = ($ini -split '\r?\n') -join "`r`n"
        $ini += "`r`n"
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
    if (!$Demo -and $Portable) {
        $key = Get-QLChatPortableKey $dataDirectory -Setup:$ReplaceKey
        if (!$key) { return }
        $start.EnvironmentVariables['OPENAI_API_KEY'] = $key
    } elseif (!$Demo -and $OpenRouterFree) {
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
    if ($DebugConsole) { [Console]::Error.WriteLine($_.Exception.Message) }
    else {
        Add-Type -AssemblyName System.Windows.Forms
        [Windows.Forms.MessageBox]::Show($_.Exception.Message, 'QL Chat', 'OK', 'Error') | Out-Null
    }
    exit 1
} finally {
    if ($launchLock) { $launchLock.Dispose() }
}
