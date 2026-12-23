function Show-QLChatOpenRouterSetup {
    Add-Type -AssemblyName System.Windows.Forms
    Add-Type -AssemblyName System.Drawing
    [Windows.Forms.Application]::EnableVisualStyles()

    $form = [Windows.Forms.Form]::new()
    try {
        $form.Text = 'QL Chat Free setup'
        $form.ClientSize = [Drawing.Size]::new(490, 219)
        $form.StartPosition = 'CenterScreen'
        $form.FormBorderStyle = 'FixedDialog'
        $form.MaximizeBox = $false
        $form.MinimizeBox = $false
        $form.AutoScaleMode = 'Font'
        $form.Font = [Drawing.SystemFonts]::MessageBoxFont

        $steps = [Windows.Forms.Label]::new()
        $steps.SetBounds(16, 15, 456, 39)
        $steps.Text = "Open the OpenRouter keys page and sign up or sign in.`r`nCreate an API key, then paste it below."
        $form.Controls.Add($steps)

        $open = [Windows.Forms.Button]::new()
        $open.SetBounds(16, 58, 172, 29)
        $open.Text = 'Open OpenRouter keys'
        $form.Controls.Add($open)

        $label = [Windows.Forms.Label]::new()
        $label.SetBounds(16, 99, 420, 18)
        $label.Text = '&OpenRouter API key'
        $form.Controls.Add($label)

        $inputKey = [Windows.Forms.TextBox]::new()
        $inputKey.SetBounds(16, 118, 456, 26)
        $inputKey.UseSystemPasswordChar = $true
        $inputKey.MaxLength = 512
        $form.Controls.Add($inputKey)

        $status = [Windows.Forms.Label]::new()
        $status.SetBounds(16, 148, 456, 29)
        $status.Text = 'Windows saves the key for your account. OpenRouter handles replies.'
        $form.Controls.Add($status)

        $save = [Windows.Forms.Button]::new()
        $save.SetBounds(267, 180, 120, 28)
        $save.Text = 'Save and start'
        $form.AcceptButton = $save
        $form.Controls.Add($save)

        $cancel = [Windows.Forms.Button]::new()
        $cancel.SetBounds(395, 180, 77, 28)
        $cancel.Text = 'Cancel'
        $cancel.DialogResult = 'Cancel'
        $form.CancelButton = $cancel
        $form.Controls.Add($cancel)

        $open.Add_Click({
            try { Start-Process 'https://openrouter.ai/keys' }
            catch { $status.Text = 'Open https://openrouter.ai/keys in your browser.' }
        })
        $save.Add_Click({
            $key = $inputKey.Text.Trim()
            if ($key -cnotmatch '\Ask-or-[A-Za-z0-9_-]+\z') {
                $status.Text = 'Paste the OpenRouter API key beginning with sk-or-.'
                $inputKey.Focus() | Out-Null
                return
            }
            $status.Text = 'Checking the key with OpenRouter...'
            $status.Refresh()
            try {
                Invoke-WebRequest -Uri 'https://openrouter.ai/api/v1/key' -UseBasicParsing `
                    -Headers @{ Authorization = "Bearer $key" } -MaximumRedirection 0 -TimeoutSec 10 -ErrorAction Stop | Out-Null
                $form.Tag = ConvertTo-SecureString -String $key -AsPlainText -Force
                $form.DialogResult = 'OK'
            } catch {
                $response = $_.Exception.Response
                $status.Text = if ($null -ne $response -and [int]$response.StatusCode -in 401,403) {
                    'OpenRouter rejected the key. Copy an active API key and try again.'
                } else {
                    'Could not check the key. Check your connection and try again.'
                }
            }
        })

        if ($form.ShowDialog() -eq 'OK') { return $form.Tag }
    } finally {
        if ($null -ne $inputKey) { $inputKey.Clear() }
        $form.Dispose()
    }
}

function Get-QLChatOpenRouterKey([switch]$Configure) {
    $directory = Join-Path $env:LOCALAPPDATA 'QLChat'
    $path = Join-Path $directory 'openrouter-key.txt'
    if (!$Configure) {
        if (![string]::IsNullOrWhiteSpace($env:OPENROUTER_API_KEY)) { return $env:OPENROUTER_API_KEY.Trim() }
        if ([IO.File]::Exists($path)) {
            try {
                $storedKey = ConvertTo-SecureString -String ([IO.File]::ReadAllText($path)) -ErrorAction Stop
                try { return [Net.NetworkCredential]::new('', $storedKey).Password }
                finally { $storedKey.Dispose() }
            } catch {
                # The user can replace a key that Windows cannot decrypt.
            }
        }
    }

    $secret = Show-QLChatOpenRouterSetup
    if ($null -eq $secret) { return }
    try {
        [IO.Directory]::CreateDirectory($directory) | Out-Null
        $temporary = Join-Path $directory ([IO.Path]::GetRandomFileName())
        try {
            # Without an explicit encryption key, Windows PowerShell uses current-user DPAPI.
            [IO.File]::WriteAllText($temporary, (ConvertFrom-SecureString -SecureString $secret))
            if ([IO.File]::Exists($path)) { [IO.File]::Replace($temporary, $path, [NullString]::Value) }
            else { [IO.File]::Move($temporary, $path) }
        } finally { [IO.File]::Delete($temporary) }
        return [Net.NetworkCredential]::new('', $secret).Password
    } finally { $secret.Dispose() }
}
