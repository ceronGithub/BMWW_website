# Notification ng bagong chat kahit sarado ang Dashboard. Read-only sa Server path.
$created = $false
$mutex = New-Object System.Threading.Mutex($true, 'Local\BMWW_chat_notify', [ref]$created)
if (-not $created) { exit }
Add-Type -AssemblyName System.Windows.Forms, System.Drawing

$key = [Convert]::FromBase64String('c5jeb8ZWdnQul9isQSvAiXDgdAGyT8PPxI7QDAlvanY=')   # kapareho ng ChatKey sa DashChat.cs
function Read-Chat($file) {
    $data = [IO.File]::ReadAllBytes($file)
    $aes = [Security.Cryptography.Aes]::Create()
    try {
        $aes.Key = $key
        $aes.IV = [byte[]]$data[0..15]
        $plain = $aes.CreateDecryptor().TransformFinalBlock($data, 16, $data.Length - 16)
        [Text.Encoding]::UTF8.GetString($plain) | ConvertFrom-Json
    } finally { $aes.Dispose() }
}

$settings = Join-Path $env:APPDATA 'Dashboard\dashboard_settings.json'
$known = @{}
$server = ''
$first = $true

$icon = New-Object System.Windows.Forms.NotifyIcon
$icon.Icon = [System.Drawing.SystemIcons]::Information
$icon.Text = 'Dashboard chat'
$icon.Visible = $true

while ($true) {
    try {
        $path = "$((Get-Content -LiteralPath $settings -Raw -ErrorAction Stop | ConvertFrom-Json).ServerPath)".Trim()
        if ($path -ne $server) { $server = $path; $known = @{}; $first = $true }
        if ($server -and (Test-Path -LiteralPath $server)) {
            $new = @()
            $from = (Get-Date).AddDays(-1).ToString('yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture)
            $root = Join-Path $server 'chat'
            # kahapon pataas, kasama ang "future" na folder (mali ang petsa ng PC ng sender)
            $dirs = @(Get-ChildItem -LiteralPath $root -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -match '^\d{4}-\d{2}-\d{2}$' -and $_.Name -ge $from })
            foreach ($d in $dirs) {
                $dir = $d.FullName
                foreach ($f in Get-ChildItem -LiteralPath $dir -Filter '*.CMPCbmchat') {
                    if ($known.ContainsKey($f.Name)) { continue }
                    try { $m = Read-Chat $f.FullName } catch { continue }   # sira o lumang file: laktawan
                    $known[$f.Name] = $true
                    if ($m.Pc -ne $env:COMPUTERNAME) { $new += $m }
                }
            }
            # kapag bukas ang window ng Dashboard, ang CHAT button na ang bahala
            $open = Get-Process -Name 'BMWW-Dashboard' -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 }
            if (-not $first -and $new.Count -gt 0 -and -not $open) {
                $last = $new | Sort-Object At | Select-Object -Last 1
                $title = if ($new.Count -eq 1) { "Chat: $($last.By) ($($last.Pc))" } else { "Chat: $($new.Count) bagong message" }
                $icon.ShowBalloonTip(8000, $title, "$($last.Text)", 'Info')
            }
            $first = $false
        }
    } catch { }   # susubukan ulit sa susunod na ikot
    for ($i = 0; $i -lt 30; $i++) { [System.Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 100 }
}
