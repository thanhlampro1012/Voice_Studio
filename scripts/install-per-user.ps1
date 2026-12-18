param(
    [switch]$NoDesktopShortcut
)

$ErrorActionPreference = 'Stop'

$sourceDir = $PSScriptRoot
$exeCandidate = Join-Path $sourceDir 'VoiceStudio.App.exe'
if (-not (Test-Path $exeCandidate)) {
    Write-Error "Run install-per-user.ps1 from inside an unpacked Voice Studio Lite or Standalone release folder."
    exit 1
}

# Install per-user binaries under %LOCALAPPDATA%\Programs\VoiceStudio (separate from %LOCALAPPDATA%\VoiceStudio user data per docs/07_RELEASE.md)
$installDir = Join-Path $env:LOCALAPPDATA 'Programs\VoiceStudio'
Write-Host "Installing Voice Studio (non-admin per-user) to: $installDir"

Get-Process -Name 'VoiceStudio.App' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 300

New-Item -ItemType Directory -Force -Path $installDir | Out-Null
Copy-Item -Path (Join-Path $sourceDir '*') -Destination $installDir -Recurse -Force

$targetExe = Join-Path $installDir 'VoiceStudio.App.exe'
$iconPath = Join-Path $installDir 'assets\icons\voicestudio.ico'
if (-not (Test-Path $iconPath)) {
    $iconPath = "$targetExe,0"
}

$wsh = New-Object -ComObject WScript.Shell
$startMenuDir = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs'
$startShortcut = $wsh.CreateShortcut((Join-Path $startMenuDir 'Voice Studio.lnk'))
$startShortcut.TargetPath = $targetExe
$startShortcut.WorkingDirectory = $installDir
$startShortcut.IconLocation = $iconPath
$startShortcut.Description = 'Voice Studio — Offline Real-Time Voice Changer, Karaoke & Recorder'
$startShortcut.Save()

if (-not $NoDesktopShortcut) {
    $desktopDir = [Environment]::GetFolderPath('Desktop')
    $deskShortcut = $wsh.CreateShortcut((Join-Path $desktopDir 'Voice Studio.lnk'))
    $deskShortcut.TargetPath = $targetExe
    $deskShortcut.WorkingDirectory = $installDir
    $deskShortcut.IconLocation = $iconPath
    $deskShortcut.Description = 'Voice Studio — Offline Real-Time Voice Changer, Karaoke & Recorder'
    $deskShortcut.Save()
}

Write-Host "Done! Voice Studio installed to $installDir (Start Menu shortcut created; Microphone stays OFF until you launch and start Live)."
