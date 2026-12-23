param([switch]$Demo, [switch]$DebugConsole, [switch]$Qpc)

$ErrorActionPreference = 'Stop'
try {
    $shared = Join-Path $PSScriptRoot 'shared'
    $artifacts = 'C:\Source\codex-workspace\artifacts\qlchat'
    $bridge = Join-Path $artifacts 'windows\QLChat.Bridge.exe'
    $client = Join-Path $shared 'qlchat_exe'
    $toolkit = Join-Path $shared 'turbo_tk'
    if ($Qpc) {
        $profile = Join-Path $artifacts 'qpc'
        $emulator = Join-Path $profile 'QPC2.exe'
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
        $smsqe = Join-Path $profile 'smsqe.bin'
        if (!(Test-Path -LiteralPath $smsqe -PathType Leaf)) { throw "QL Chat could not find $smsqe." }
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

    if (!$Demo) { . C:\Source\codex-workspace\Use-OpenAI.ps1 }

    $start = New-Object System.Diagnostics.ProcessStartInfo
    $start.FileName = $bridge
    $start.WorkingDirectory = $PSScriptRoot
    $start.UseShellExecute = $false
    $start.CreateNoWindow = !$DebugConsole
    $start.RedirectStandardError = !$DebugConsole
    $demoArg = if ($Demo) { ' --demo' } else { '' }
    $start.Arguments = '"{0}"{1} {2} "{3}" "{4}"' -f $shared, $demoArg, $emulatorOption, $emulator, $config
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
