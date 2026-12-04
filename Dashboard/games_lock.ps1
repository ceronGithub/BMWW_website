# games_lock.ps1 - palitan ang lock file ng password ng Games (settings\games_password.lock sa Server path).
# Hinihingi ang LOCK PASSWORD. Kapag mali ang lock password, walang babaguhin.
# Format ng file = kapareho ng GamesLock.cs ng Dashboard (PBKDF2-SHA256 100000 rounds, AES-256-CBC, HMAC-SHA256).
param([string]$Server = '')

$ErrorActionPreference = 'Stop'
$LockHash = 'a0b6a6e3efc290528042f2fffc4b6600e047f351b9f5fb55fbe5fb8c3b454bad'   # SHA256("tdk-games-lock|" + lock password)

function ToPlain($secure) {
    $b = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
    try { return [Runtime.InteropServices.Marshal]::PtrToStringBSTR($b) } finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($b) }
}

function Sha256Hex([string]$text) {
    $sha = [Security.Cryptography.SHA256]::Create()
    return ([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($text))) -replace '-', '').ToLower()
}

if (-not $Server) {
    $settings = Join-Path $env:APPDATA 'Dashboard\dashboard_settings.json'
    if (Test-Path $settings) { try { $Server = [string](Get-Content $settings -Raw | ConvertFrom-Json).ServerPath } catch { } }
    $typed = Read-Host ("Server path" + $(if ($Server) { " [$Server]" } else { '' }))
    if ($typed.Trim()) { $Server = $typed.Trim() }
}
if (-not $Server -or -not (Test-Path $Server)) { Write-Host 'The Server path was not found.' -ForegroundColor Red; exit 1 }

$lock = ToPlain (Read-Host 'Lock password' -AsSecureString)
if ((Sha256Hex ("tdk-games-lock|" + $lock)) -ne $LockHash) { Write-Host 'Wrong lock password. Nothing was changed.' -ForegroundColor Red; exit 1 }

$new1 = ToPlain (Read-Host 'New Games password' -AsSecureString)
$new2 = ToPlain (Read-Host 'Confirm new Games password' -AsSecureString)
if ($new1.Length -lt 4) { Write-Host 'The new password must have at least 4 characters.' -ForegroundColor Red; exit 1 }
if ($new1 -ne $new2) { Write-Host 'The two passwords do not match.' -ForegroundColor Red; exit 1 }

$salt = New-Object byte[] 16; $iv = New-Object byte[] 16
$rng = [Security.Cryptography.RandomNumberGenerator]::Create(); $rng.GetBytes($salt); $rng.GetBytes($iv)

$kdf = New-Object Security.Cryptography.Rfc2898DeriveBytes ([Text.Encoding]::UTF8.GetBytes($lock)), $salt, 100000, ([Security.Cryptography.HashAlgorithmName]::SHA256)
$keys = $kdf.GetBytes(64)
$encKey = $keys[0..31]; $macKey = $keys[32..63]

$aes = [Security.Cryptography.Aes]::Create()
$aes.Mode = 'CBC'; $aes.Padding = 'PKCS7'; $aes.Key = [byte[]]$encKey; $aes.IV = $iv
$plain = [Text.Encoding]::UTF8.GetBytes($new1)
$data = $aes.CreateEncryptor().TransformFinalBlock($plain, 0, $plain.Length)

$hmac = New-Object Security.Cryptography.HMACSHA256 (, ([byte[]]$macKey))
$mac = $hmac.ComputeHash([byte[]]($iv + $data))

$body = [ordered]@{ V = 1; Salt = [Convert]::ToBase64String($salt); Iv = [Convert]::ToBase64String($iv); Data = [Convert]::ToBase64String($data); Mac = [Convert]::ToBase64String($mac) } | ConvertTo-Json
$dir = Join-Path $Server 'settings'
New-Item -ItemType Directory -Force -Path $dir | Out-Null
$file = Join-Path $dir 'games_password.lock'
$temp = $file + '.tmp'
[IO.File]::WriteAllText($temp, $body, (New-Object Text.UTF8Encoding $false))
Move-Item -Force $temp $file
Write-Host "Done. The Games password was changed: $file" -ForegroundColor Green
