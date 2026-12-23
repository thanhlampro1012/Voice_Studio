$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
Push-Location $repoRoot
try {
    [xml]$buildProps = Get-Content -Path (Join-Path $repoRoot 'Directory.Build.props') -Encoding UTF8
    $version = ($buildProps.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version.Trim()
    if (-not $version) {
        Write-Error 'Could not read <Version> from Directory.Build.props'
        exit 1
    }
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

    $requiredSoundAssets = @('chime.wav', 'clap.wav', 'beep.wav', 'PROVENANCE.md')

    # Copy friendly .NET 10 Desktop Runtime checker launcher into Lite folder (SYS-01 / docs/07_RELEASE.md)
    Copy-Item -Path (Join-Path $repoRoot 'scripts/Launch_VoiceStudio.cmd') -Destination (Join-Path $liteOut 'Launch_VoiceStudio.cmd') -Force

    # Generate deterministic SPDX 2.3 JSON Software Bill of Materials (SBOM)
    $sbomPath = Join-Path $releaseDir 'sbom.spdx.json'
    $dotnetVer = (dotnet --list-runtimes | Select-String 'Microsoft\.WindowsDesktop\.App 10\.' | Select-Object -First 1)
    $runtimeVersion = if ($dotnetVer -and $dotnetVer.ToString() -match '10\.\d+\.\d+') { $Matches[0] } else { '10.0.0' }
    $sbomObject = [ordered]@{
        spdxVersion       = 'SPDX-2.3'
        dataLicense       = 'CC0-1.0'
        SPDXID            = 'SPDXRef-DOCUMENT'
        name              = "VoiceStudio-$version-win-x64"
        documentNamespace = "https://voicestudio.local/spdx/$version"
        creationInfo      = [ordered]@{
            created  = (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')
            creators = @('Tool: VoiceStudio-package.ps1')
        }
        packages          = @(
            [ordered]@{
                SPDXID           = 'SPDXRef-Package-VoiceStudio'
                name             = 'VoiceStudio'
                versionInfo      = $version
                downloadLocation = 'NOASSERTION'
                filesAnalyzed    = $false
                licenseConcluded = 'NOASSERTION'
                licenseDeclared  = 'NOASSERTION'
                supplier         = 'Organization: Voice Studio'
            },
            [ordered]@{
                SPDXID           = 'SPDXRef-Package-NAudio-Wasapi'
                name             = 'NAudio.Wasapi'
                versionInfo      = '3.3.0'
                downloadLocation = 'https://www.nuget.org/packages/NAudio.Wasapi/3.3.0'
                filesAnalyzed    = $false
                licenseConcluded = 'MIT'
                licenseDeclared  = 'MIT'
                externalRefs     = @([ordered]@{ referenceCategory = 'PACKAGE-MANAGER'; referenceType = 'purl'; referenceLocator = 'pkg:nuget/NAudio.Wasapi@3.3.0' })
            },
            [ordered]@{
                SPDXID           = 'SPDXRef-Package-NAudio-Core'
                name             = 'NAudio.Core'
                versionInfo      = '3.3.0'
                downloadLocation = 'https://www.nuget.org/packages/NAudio.Core/3.3.0'
                filesAnalyzed    = $false
                licenseConcluded = 'MIT'
                licenseDeclared  = 'MIT'
                externalRefs     = @([ordered]@{ referenceCategory = 'PACKAGE-MANAGER'; referenceType = 'purl'; referenceLocator = 'pkg:nuget/NAudio.Core@3.3.0' })
            },
            [ordered]@{
                SPDXID           = 'SPDXRef-Package-System-Numerics-Tensors'
                name             = 'System.Numerics.Tensors'
                versionInfo      = '9.0.0'
                downloadLocation = 'https://www.nuget.org/packages/System.Numerics.Tensors/9.0.0'
                filesAnalyzed    = $false
                licenseConcluded = 'MIT'
                licenseDeclared  = 'MIT'
                externalRefs     = @([ordered]@{ referenceCategory = 'PACKAGE-MANAGER'; referenceType = 'purl'; referenceLocator = 'pkg:nuget/System.Numerics.Tensors@9.0.0' })
            },
            [ordered]@{
                SPDXID           = 'SPDXRef-Package-DotNet-WindowsDesktop-Runtime'
                name             = 'Microsoft.WindowsDesktop.App.Runtime.win-x64'
                versionInfo      = $runtimeVersion
                downloadLocation = 'https://dotnet.microsoft.com/download/dotnet/10.0'
                filesAnalyzed    = $false
                licenseConcluded = 'MIT'
                licenseDeclared  = 'MIT'
            },
            [ordered]@{
                SPDXID           = 'SPDXRef-Package-SoundboardAssets'
                name             = 'VoiceStudio.Soundboard.FirstPartyAssets'
                versionInfo      = $version
                downloadLocation = 'NOASSERTION'
                filesAnalyzed    = $false
                licenseConcluded = 'CC0-1.0'
                licenseDeclared  = 'CC0-1.0'
                comment          = 'Synthesized deterministically by SoundboardSynthesizer.cs (chime.wav, clap.wav, beep.wav)'
            },
            [ordered]@{
                SPDXID           = 'SPDXRef-Package-IconAssets'
                name             = 'VoiceStudio.Icon.FirstPartyAssets'
                versionInfo      = $version
                downloadLocation = 'NOASSERTION'
                filesAnalyzed    = $false
                licenseConcluded = 'CC0-1.0'
                licenseDeclared  = 'CC0-1.0'
                comment          = 'First-party icon drawn by VoiceFace.cs (assets/icons/voicestudio.ico)'
            },
            [ordered]@{
                SPDXID           = 'SPDXRef-Package-Fonts'
                name             = 'Paytone One, K2D'
                versionInfo      = 'google-fonts'
                downloadLocation = 'https://github.com/google/fonts'
                filesAnalyzed    = $false
                licenseConcluded = 'OFL-1.1'
                licenseDeclared  = 'OFL-1.1'
                comment          = 'Embedded in VoiceStudio.App.dll; license texts are shipped in assets/fonts'
            }
        )
    }
    ($sbomObject | ConvertTo-Json -Depth 6) | Out-File -FilePath $sbomPath -Encoding utf8

    foreach ($dir in @($liteOut, $standaloneOut)) {
        Copy-Item -Path (Join-Path $repoRoot 'THIRD_PARTY_NOTICES.md') -Destination (Join-Path $dir 'THIRD_PARTY_NOTICES.md') -Force
        Copy-Item -Path (Join-Path $repoRoot 'docs/QUICKSTART_VI.md') -Destination (Join-Path $dir 'QUICKSTART_VI.md') -Force
        Copy-Item -Path (Join-Path $repoRoot 'scripts/install-per-user.ps1') -Destination (Join-Path $dir 'install-per-user.ps1') -Force
        Copy-Item -Path (Join-Path $repoRoot 'scripts/uninstall-per-user.ps1') -Destination (Join-Path $dir 'uninstall-per-user.ps1') -Force
        Copy-Item -Path $sbomPath -Destination (Join-Path $dir 'sbom.spdx.json') -Force

        $iconDestDir = Join-Path $dir 'assets/icons'
        New-Item -ItemType Directory -Force -Path $iconDestDir | Out-Null
        Copy-Item -Path (Join-Path $repoRoot 'assets/icons/voicestudio.ico') -Destination (Join-Path $iconDestDir 'voicestudio.ico') -Force
        Copy-Item -Path (Join-Path $repoRoot 'assets/icons/PROVENANCE.md') -Destination (Join-Path $iconDestDir 'PROVENANCE.md') -Force

        $fontDestDir = Join-Path $dir 'assets/fonts'
        New-Item -ItemType Directory -Force -Path $fontDestDir | Out-Null
        Copy-Item -Path (Join-Path $repoRoot 'src/VoiceStudio.App/Fonts/*-OFL.txt') -Destination $fontDestDir -Force

        $pdbs = Get-ChildItem -Path $dir -Recurse -Filter '*.pdb'
        if ($pdbs.Count -gt 0) {
            Write-Error "Unexpected PDB files found in publish output: $($pdbs.FullName -join ', ')"
            exit 1
        }

        foreach ($asset in $requiredSoundAssets) {
            $assetPath = Join-Path $dir "assets/sounds/$asset"
            if (-not (Test-Path $assetPath)) {
                Write-Error "Missing required soundboard asset in publish folder: $assetPath"
                exit 1
            }
        }
    }

    $liteZip = Join-Path $releaseDir "VoiceStudio-$version-win-x64-lite.zip"
    $standaloneZip = Join-Path $releaseDir "VoiceStudio-$version-win-x64-standalone.zip"
    Compress-Archive -Path "$liteOut\*" -DestinationPath $liteZip -CompressionLevel Optimal -Force
    Compress-Archive -Path "$standaloneOut\*" -DestinationPath $standaloneZip -CompressionLevel Optimal -Force

    $checksumsPath = Join-Path $releaseDir 'SHA256SUMS.txt'
    $hashes = foreach ($artifactFile in @($liteZip, $standaloneZip, $sbomPath)) {
        $h = (Get-FileHash -Path $artifactFile -Algorithm SHA256).Hash.ToLowerInvariant()
        "$h  $(Split-Path -Leaf $artifactFile)"
    }
    $hashes | Out-File -FilePath $checksumsPath -Encoding utf8

    $liteZipMiB = [math]::Round((Get-Item $liteZip).Length / 1MB, 2)
    $liteDirMiB = [math]::Round(((Get-ChildItem $liteOut -Recurse -File | Measure-Object -Property Length -Sum).Sum) / 1MB, 2)
    $standaloneZipMiB = [math]::Round((Get-Item $standaloneZip).Length / 1MB, 2)
    $standaloneDirMiB = [math]::Round(((Get-ChildItem $standaloneOut -Recurse -File | Measure-Object -Property Length -Sum).Sum) / 1MB, 2)

    Write-Host "Lite ZIP:       $liteZipMiB MiB (budget <= 25 MiB) | Unpacked: $liteDirMiB MiB"
    Write-Host "Standalone ZIP: $standaloneZipMiB MiB (budget <= 100 MiB) | Unpacked: $standaloneDirMiB MiB (budget <= 200 MiB)"
    Write-Host "Checksums:      $checksumsPath"

    if ($liteZipMiB -gt 25.0) { Write-Error "Lite ZIP exceeded 25 MiB budget: $liteZipMiB MiB"; exit 1 }
    if ($standaloneZipMiB -gt 100.0) { Write-Error "Standalone ZIP exceeded 100 MiB budget: $standaloneZipMiB MiB"; exit 1 }
    if ($standaloneDirMiB -gt 200.0) { Write-Error "Standalone unpacked folder exceeded 200 MiB budget: $standaloneDirMiB MiB"; exit 1 }
}
finally {
    Pop-Location
}
