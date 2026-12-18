@echo off
setlocal EnableExtensions
chcp 65001 >nul 2>&1

set "APP_EXE=%~dp0VoiceStudio.App.exe"
if not exist "%APP_EXE%" (
    echo [Voice Studio] Khong tim thay VoiceStudio.App.exe trong thu muc hien tai.
    echo [Voice Studio] Cannot find VoiceStudio.App.exe in the current folder.
    pause
    exit /b 1
)

set "HAS_RUNTIME=0"
if exist "%ProgramFiles%\dotnet\shared\Microsoft.WindowsDesktop.App\10.*" set "HAS_RUNTIME=1"
if "%HAS_RUNTIME%"=="0" (
    dotnet --list-runtimes 2>nul | findstr /I /C:"Microsoft.WindowsDesktop.App 10." >nul 2>&1
    if not errorlevel 1 set "HAS_RUNTIME=1"
)

if "%HAS_RUNTIME%"=="1" (
    start "" "%APP_EXE%" %*
    exit /b 0
)

echo ============================================================================
echo   Voice Studio (Lite Edition) - Thieu .NET 10 Desktop Runtime (win-x64)
echo ============================================================================
echo.
echo [VI] Ban Lite sieu nhe (~0.5 MB) can Microsoft .NET 10 Desktop Runtime (x64).
echo      Ban co the:
echo      1. Tai .NET 10 Desktop Runtime chinh chu Microsoft (mien phi, khong can SDK):
echo         https://dotnet.microsoft.com/download/dotnet/10.0
echo      2. Hoac dung ban VoiceStudio Standalone ZIP (chay ngay khong can cai them).
echo.
echo [EN] The ultra-light Lite package requires Microsoft .NET 10 Desktop Runtime (x64).
echo      Download official Desktop Runtime x64 from:
echo      https://dotnet.microsoft.com/download/dotnet/10.0
echo      Or use the VoiceStudio Standalone ZIP (zero prerequisites).
echo ============================================================================
echo.
choice /C YN /N /M "Mo trang tai .NET 10 chinh thuc cua Microsoft ngay bay gio? / Open download page? [Y/N]: "
if errorlevel 2 exit /b 2
start "" "https://dotnet.microsoft.com/download/dotnet/10.0"
exit /b 2
