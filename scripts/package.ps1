$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
Push-Location $repoRoot
try {
    $version = '0.1.0-m0'
    $appProject = 'src/VoiceStudio.App/VoiceStudio.App.csproj'
    $liteOut = Join-Path $repoRoot 'artifacts/publish/lite'
    $standaloneOut = Join-Path $repoRoot 'artifacts/publish/standalone'
    $releaseDir = Join-Path $repoRoot 'artifacts/release'

    foreach ($dir in @($liteOut, $standaloneOut, $releaseDir)) {
        if (Test-Path $dir) {
            Remove-Item -Path $dir -Recurse -Force
        }
        New-Item -ItemType Directory -Force -Path $dir | Out-Null
    }

    Write-Host '=== Restore locked mode ==='
    dotnet restore $appProject -r win-x64 --locked-mode
    if ($LASTEXITCODE -ne 0) {
        Write-Error "dotnet restore --locked-mode failed with exit code $LASTEXITCODE"
        exit $LASTEXITCODE
    }

    Write-Host '=== Publish Lite (win-x64, framework-dependent) ==='
    dotnet publish $appProject -c Release -r win-x64 --self-contained false --no-restore -o $liteOut
    if ($LASTEXITCODE -ne 0) {
        Write-Error "Lite publish failed with exit code $LASTEXITCODE"
        exit $LASTEXITCODE
    }

    Write-Host '=== Publish Standalone (win-x64, self-contained) ==='
    dotnet publish $appProject -c Release -r win-x64 --self-contained true --no-restore -o $standaloneOut
    if ($LASTEXITCODE -ne 0) {
        Write-Error "Standalone publish failed with exit code $LASTEXITCODE"
        exit $LASTEXITCODE
    }

    foreach ($dir in @($liteOut, $standaloneOut)) {
        Copy-Item -Path (Join-Path $repoRoot 'THIRD_PARTY_NOTICES.md') -Destination (Join-Path $dir 'THIRD_PARTY_NOTICES.md') -Force
        $pdbs = Get-ChildItem -Path $dir -Recurse -Filter '*.pdb'
        if ($pdbs.Count -gt 0) {
            Write-Error "Unexpected PDB files found in publish output: $($pdbs.FullName -join ', ')"
            exit 1
        }
    }

    $liteZip = Join-Path $releaseDir "VoiceStudio-$version-win-x64-lite.zip"
    $standaloneZip = Join-Path $releaseDir "VoiceStudio-$version-win-x64-standalone.zip"
    Compress-Archive -Path "$liteOut\*" -DestinationPath $liteZip -CompressionLevel Optimal -Force
    Compress-Archive -Path "$standaloneOut\*" -DestinationPath $standaloneZip -CompressionLevel Optimal -Force

    $checksumsPath = Join-Path $releaseDir 'SHA256SUMS.txt'
    $hashes = foreach ($zip in @($liteZip, $standaloneZip)) {
        $h = (Get-FileHash -Path $zip -Algorithm SHA256).Hash.ToLowerInvariant()
        "$h  $(Split-Path -Leaf $zip)"
    }
    $hashes | Out-File -FilePath $checksumsPath -Encoding utf8

    $liteZipMiB = [math]::Round((Get-Item $liteZip).Length / 1MB, 2)
    $liteDirMiB = [math]::Round(((Get-ChildItem $liteOut -Recurse -File | Measure-Object -Property Length -Sum).Sum) / 1MB, 2)
    $standaloneZipMiB = [math]::Round((Get-Item $standaloneZip).Length / 1MB, 2)
    $standaloneDirMiB = [math]::Round(((Get-ChildItem $standaloneOut -Recurse -File | Measure-Object -Property Length -Sum).Sum) / 1MB, 2)

    Write-Host "Lite ZIP:       $liteZipMiB MiB (budget <= 25 MiB) | Unpacked: $liteDirMiB MiB"
    Write-Host "Standalone ZIP: $standaloneZipMiB MiB (budget <= 100 MiB) | Unpacked: $standaloneDirMiB MiB (budget <= 200 MiB)"
    Write-Host "Checksums:      $checksumsPath"
}
finally {
    Pop-Location
}
