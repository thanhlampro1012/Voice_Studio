param(
    [switch]$RemoveUserData
)

$ErrorActionPreference = 'Stop'

Write-Host 'Stopping Voice Studio if currently running...'
Get-Process -Name 'VoiceStudio.App' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 350

# 1. Remove optional Windows Startup HKCU entry if enabled
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
if (Test-Path $runKey) {
    Remove-ItemProperty -Path $runKey -Name 'VoiceStudio' -ErrorAction SilentlyContinue
}

# 2. Remove Start Menu & Desktop shortcuts
$shortcuts = @(
    (Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\Voice Studio.lnk'),
    (Join-Path ([Environment]::GetFolderPath('Desktop')) 'Voice Studio.lnk')
)
foreach ($lnk in $shortcuts) {
    if (Test-Path $lnk) {
        Remove-Item -Path $lnk -Force
    }
}

# 3. Remove application binaries (%LOCALAPPDATA%\Programs\VoiceStudio)
$installDir = Join-Path $env:LOCALAPPDATA 'Programs\VoiceStudio'
if (Test-Path $installDir) {
    Remove-Item -Path $installDir -Recurse -Force
    Write-Host "Removed installed binaries: $installDir"
}

# 4. Preserve user presets/settings (%LOCALAPPDATA%\VoiceStudio) & recordings by default (docs/07_RELEASE.md)
$userDataDir = Join-Path $env:LOCALAPPDATA 'VoiceStudio'
if ($RemoveUserData -and (Test-Path $userDataDir)) {
    Remove-Item -Path $userDataDir -Recurse -Force
    Write-Host "Removed user settings/presets directory: $userDataDir (saved WAV files in Music\Voice Studio are never deleted automatically)."
}
else {
    Write-Host "Preserved user presets & settings in: $userDataDir (pass -RemoveUserData to delete app config)."
}
