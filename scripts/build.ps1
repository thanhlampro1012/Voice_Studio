$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
Push-Location $repoRoot
try {
    Write-Host '=== Voice Studio: Restore (locked mode) ==='
    dotnet restore VoiceStudio.sln --locked-mode
    if ($LASTEXITCODE -ne 0) {
        Write-Error "dotnet restore --locked-mode failed with exit code $LASTEXITCODE"
        exit $LASTEXITCODE
    }

    Write-Host '=== Voice Studio: Build Release ==='
    dotnet build VoiceStudio.sln -c Release --no-restore
    if ($LASTEXITCODE -ne 0) {
        Write-Error "dotnet build failed with exit code $LASTEXITCODE"
        exit $LASTEXITCODE
    }

    Write-Host 'BUILD SUCCEEDED (Release, locked mode).'
}
finally {
    Pop-Location
}
