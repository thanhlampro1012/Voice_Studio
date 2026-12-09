$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
Push-Location $repoRoot
try {
    Write-Host '=== Blueprint Static Check ==='
    python tools/validate_blueprint.py
    if ($LASTEXITCODE -ne 0) {
        Write-Error "validate_blueprint.py failed with exit code $LASTEXITCODE"
        exit $LASTEXITCODE
    }

    Write-Host '=== Unit & Contract Tests (Release) ==='
    dotnet test VoiceStudio.sln -c Release --no-build --verbosity normal
    if ($LASTEXITCODE -ne 0) {
        Write-Error "dotnet test failed with exit code $LASTEXITCODE"
        exit $LASTEXITCODE
    }

    Write-Host 'ALL M0 AUTOMATED TESTS PASSED.'
}
finally {
    Pop-Location
}
