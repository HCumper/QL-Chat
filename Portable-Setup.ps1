function Select-QLChatEmulator([string]$Directory, [switch]$Setup, [string]$EmulatorPath) {
    $selectionFile = Join-Path $Directory 'emulator.txt'
    $savedEmulator = if ([IO.File]::Exists($selectionFile)) { [IO.File]::ReadAllText($selectionFile).Trim() }
    if (!$EmulatorPath) {
        if (!$Setup -and [IO.File]::Exists($savedEmulator)) { return $savedEmulator }

        Add-Type -AssemblyName System.Windows.Forms
        $dialog = [Windows.Forms.OpenFileDialog]::new()
        try {
            $dialog.Title = 'Select your installed QPC II or Q-emuLator'
            $dialog.Filter = 'QL emulators (QPC2.exe; QemuLator.exe)|QPC2.exe;QemuLator.exe'
            $dialog.InitialDirectory = if ([IO.File]::Exists($savedEmulator)) {
                [IO.Path]::GetDirectoryName($savedEmulator)
            } else { [Environment]::GetFolderPath('ProgramFilesX86') }
            if ($dialog.ShowDialog() -ne 'OK') { return }
            $EmulatorPath = $dialog.FileName
        } finally { $dialog.Dispose() }
    }

    $executable = [IO.Path]::GetFullPath($EmulatorPath)
    if (![IO.File]::Exists($executable) -or [IO.Path]::GetFileName($executable) -notin 'QPC2.exe', 'QemuLator.exe') {
        throw 'Select QPC2.exe or QemuLator.exe from your emulator installation.'
    }
    [IO.File]::WriteAllText($selectionFile, $executable)
    return $executable
}

function New-QLChatQemuProfile([string]$Directory, [string]$Emulator, [string]$Shared, [string]$Template) {
    $romDirectory = Join-Path (Split-Path -Parent $Emulator) 'QL ROMs'
    $settings = @{
        MainRom = Join-Path $romDirectory 'QL_ROM_JS'
        BackRom = Join-Path $romDirectory 'TK2_rom'
        Slot1 = $Shared
    }
    foreach ($rom in $settings.MainRom, $settings.BackRom) {
        if (![IO.File]::Exists($rom)) { throw "Q-emuLator's required ROM was not found at $rom." }
    }

    $config = Join-Path $Directory 'QL Chat.QCF'
    $lines = foreach ($line in [IO.File]::ReadLines($Template)) {
        $name = ($line -split '=', 2)[0]
        if ($settings.ContainsKey($name)) { "$name=$($settings[$name])" } else { $line }
    }
    [IO.File]::WriteAllLines($config, [string[]]$lines, [Text.Encoding]::Default)
    return $config
}

function Get-QLChatPortableKey([string]$Directory, [switch]$Setup) {
    $keyFile = Join-Path $Directory 'openai-key.dat'
    if (!$Setup) {
        if ([IO.File]::Exists($keyFile)) {
            try {
                $secret = ConvertTo-SecureString -String ([IO.File]::ReadAllText($keyFile)) -ErrorAction Stop
                try { return [Net.NetworkCredential]::new('', $secret).Password }
                finally { $secret.Dispose() }
            } catch {
                # A key copied from another Windows account must be entered again.
            }
        }
        if (![string]::IsNullOrWhiteSpace($env:OPENAI_API_KEY)) { return $env:OPENAI_API_KEY.Trim() }
    }

    Add-Type -AssemblyName System.Windows.Forms
    Add-Type -AssemblyName System.Drawing
    $dialog = [Windows.Forms.Form]::new()
    try {
        $dialog.Text = 'QL Chat OpenAI setup'
        $dialog.ClientSize = [Drawing.Size]::new(460, 158)
        $dialog.StartPosition = 'CenterScreen'
        $dialog.FormBorderStyle = 'FixedDialog'
        $dialog.MinimizeBox = $false
        $dialog.MaximizeBox = $false
        $dialog.AutoScaleMode = 'Font'

        $instructions = [Windows.Forms.Label]::new()
        $instructions.SetBounds(16, 14, 428, 33)
        $instructions.Text = 'Paste an API key from an OpenAI organization with API credits.'
        $dialog.Controls.Add($instructions)

        $inputKey = [Windows.Forms.TextBox]::new()
        $inputKey.SetBounds(16, 53, 428, 26)
        $inputKey.UseSystemPasswordChar = $true
        $dialog.Controls.Add($inputKey)

        $open = [Windows.Forms.LinkLabel]::new()
        $open.SetBounds(16, 88, 300, 20)
        $open.Text = 'Open the OpenAI API keys page'
        $open.Add_LinkClicked({ Start-Process 'https://platform.openai.com/api-keys' })
        $dialog.Controls.Add($open)

        $save = [Windows.Forms.Button]::new()
        $save.SetBounds(244, 119, 110, 26)
        $save.Text = 'Save and start'
        $save.Enabled = $false
        $inputKey.Add_TextChanged({ $save.Enabled = ![string]::IsNullOrWhiteSpace($inputKey.Text) })
        $save.DialogResult = 'OK'
        $dialog.AcceptButton = $save
        $dialog.Controls.Add($save)

        $cancel = [Windows.Forms.Button]::new()
        $cancel.SetBounds(364, 119, 80, 26)
        $cancel.Text = 'Cancel'
        $cancel.DialogResult = 'Cancel'
        $dialog.CancelButton = $cancel
        $dialog.Controls.Add($cancel)

        if ($dialog.ShowDialog() -ne 'OK') { return }
        $key = $inputKey.Text.Trim()
        $secret = ConvertTo-SecureString -String $key -AsPlainText -Force
        try {
            # Windows PowerShell encrypts SecureString exports for the current Windows user.
            [IO.File]::WriteAllText($keyFile, (ConvertFrom-SecureString -SecureString $secret))
        } finally { $secret.Dispose() }
        return $key
    } finally { $dialog.Dispose() }
}
