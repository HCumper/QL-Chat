param([Parameter(Mandatory)][string]$Destination)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zipPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($zipPath)) | Out-Null
$temporary = $zipPath + '.' + [IO.Path]::GetRandomFileName()

try {
    $archive = [IO.Compression.ZipFile]::Open($temporary, [IO.Compression.ZipArchiveMode]::Create)
    try {
        $files = @{
            'README.md' = 'Portable.md'
            'Start QL Chat.cmd' = 'Start QL Chat.cmd'
            'Launch-QLChat.ps1' = 'Launch-QLChat.ps1'
            'Portable-Setup.ps1' = 'Portable-Setup.ps1'
            'ql/boot' = 'ql/boot'
            'ql/qlchat_exe' = 'ql/qlchat_exe'
            'ql/turbo_tk' = 'ql/turbo_tk'
            'ql/qpc_boot.win.gz' = 'ql/qpc_boot.win.gz'
        }
        foreach ($entry in $files.GetEnumerator()) {
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, (Join-Path $PSScriptRoot $entry.Value), $entry.Key) | Out-Null
        }

        $template = $archive.CreateEntry('QL Chat.QCF')
        $writer = [IO.StreamWriter]::new($template.Open())
        try {
            foreach ($line in [IO.File]::ReadLines((Join-Path $PSScriptRoot 'QL Chat.QCF'))) {
                $writer.WriteLine(($line -replace '^(MainRom|BackRom|Slot1)=.*$', '$1='))
            }
        } finally { $writer.Dispose() }

        $bridge = Join-Path $PSScriptRoot 'runtime/windows'
        $bridgeFiles = 'QLChat.Bridge.exe', 'QLChat.Bridge.dll', 'QLChat.Bridge.deps.json',
            'QLChat.Bridge.runtimeconfig.json', 'FSharp.Core.dll', 'FSharp.Core-LICENSE.txt'
        foreach ($file in $bridgeFiles) {
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, (Join-Path $bridge $file), "runtime/windows/$file") | Out-Null
        }
        foreach ($resource in Get-ChildItem -LiteralPath $bridge -Filter 'FSharp.Core.resources.dll' -Recurse -File) {
            $name = "runtime/windows/$($resource.Directory.Name)/$($resource.Name)"
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $resource.FullName, $name) | Out-Null
        }
    } finally { $archive.Dispose() }

    if ([IO.File]::Exists($zipPath)) { [IO.File]::Replace($temporary, $zipPath, [NullString]::Value) }
    else { [IO.File]::Move($temporary, $zipPath) }
    Get-Item -LiteralPath $zipPath
} finally { [IO.File]::Delete($temporary) }
