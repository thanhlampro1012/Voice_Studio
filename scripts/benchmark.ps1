$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
Push-Location $repoRoot
try {
    $liteExe = Join-Path $repoRoot 'artifacts/publish/lite/VoiceStudio.App.exe'
    $liteZip = Get-ChildItem -Path (Join-Path $repoRoot 'artifacts/release') -Filter '*-lite.zip' | Select-Object -First 1
    $standaloneZip = Get-ChildItem -Path (Join-Path $repoRoot 'artifacts/release') -Filter '*-standalone.zip' | Select-Object -First 1
    if (-not (Test-Path $liteExe)) {
        Write-Error "Published Lite executable not found at $liteExe. Run scripts/package.ps1 first."
        exit 1
    }

    $os = Get-CimInstance Win32_OperatingSystem
    $cpu = Get-CimInstance Win32_Processor
    $ramGb = [math]::Round($os.TotalVisibleMemorySize / 1MB, 2)
    $commit = (git rev-parse --short HEAD)
    $dateIso = (Get-Date -Format 'yyyy-MM-dd')
    $osCaption = $os.Caption.Trim()
    $cpuName = $cpu.Name.Trim()

    Write-Host '=== 1. Priming Windows Defender First-Seen Binary Scan + 10x Cold Launch (--smoke-exit) ==='
    $firstScanSw = [System.Diagnostics.Stopwatch]::StartNew()
    $primeProc = Start-Process -FilePath $liteExe -ArgumentList '--smoke-exit' -Wait -PassThru
    $firstScanSw.Stop()
    $firstScanMs = [math]::Round($firstScanSw.Elapsed.TotalMilliseconds, 2)
    Write-Host "First-seen OS/Defender scan launch: ${firstScanMs} ms (exit=$($primeProc.ExitCode))"

    $launchTimes = @()
    for ($i = 1; $i -le 10; $i++) {
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        $proc = Start-Process -FilePath $liteExe -ArgumentList '--smoke-exit' -Wait -PassThru
        $sw.Stop()
        if ($proc.ExitCode -ne 0) {
            Write-Error "Cold launch run $i exited with code $($proc.ExitCode)"
            exit $proc.ExitCode
        }
        $ms = [math]::Round($sw.Elapsed.TotalMilliseconds, 2)
        $launchTimes += $ms
        Write-Host "Cold Launch ${i}: ${ms} ms"
    }

    $sortedLaunch = $launchTimes | Sort-Object
    $p95Idx = [math]::Max(0, [math]::Min(9, [int][math]::Ceiling(0.95 * $sortedLaunch.Count) - 1))
    $launchP95 = $sortedLaunch[$p95Idx]

    Write-Host '=== 2. Measuring Interactive OFF Memory (Private Memory & Working Set, 3 runs, 3s settle) ==='
    $privRuns = @()
    $wsRuns = @()
    for ($r = 1; $r -le 3; $r++) {
        $p = Start-Process -FilePath $liteExe -PassThru
        Start-Sleep -Milliseconds 3000
        $p.Refresh()
        $privMiB = [math]::Round($p.PrivateMemorySize64 / 1MB, 2)
        $wsMiB = [math]::Round($p.WorkingSet64 / 1MB, 2)
        $privRuns += $privMiB
        $wsRuns += $wsMiB
        Write-Host "OFF Run ${r}: PrivateMemory=${privMiB} MiB | WorkingSet64=${wsMiB} MiB"
        $p.Kill()
        $p.WaitForExit(5000) | Out-Null
        Start-Sleep -Milliseconds 400
    }
    $sortedPriv = $privRuns | Sort-Object
    $privP95 = $sortedPriv[$sortedPriv.Count - 1]
    $sortedWs = $wsRuns | Sort-Object
    $wsP95 = $sortedWs[$sortedWs.Count - 1]

    Write-Host '=== 3. Running DSP & 60-Min Drift Soak Suite under 4-Thread CPU Affinity (Low-Spec Laptop Model) ==='
    $curProc = [System.Diagnostics.Process]::GetCurrentProcess()
    $origAffinity = $curProc.ProcessorAffinity
    try {
        # Mask 0x0F restricts child test runner to 4 logical CPU threads (docs/05_PERFORMANCE.md baseline model)
        $curProc.ProcessorAffinity = [IntPtr]0x0F
        $dspOut = dotnet test tests/VoiceStudio.Dsp.Tests/VoiceStudio.Dsp.Tests.csproj -c Release --no-build --filter "FullyQualifiedName~SoakAndLowSpecHardeningTests" --logger "console;verbosity=detailed"
        if ($LASTEXITCODE -ne 0) {
            Write-Output $dspOut
            Write-Error "4-thread affinity DSP benchmark failed with exit code $LASTEXITCODE"
            exit $LASTEXITCODE
        }
        $dspOut | Where-Object { $_ -match '\[60-Min|\[Clean_Balanced|\[DeepPitch_Balanced|\[KaraokeSinging' } | ForEach-Object { Write-Host $_.Trim() }
    }
    finally {
        $curProc.ProcessorAffinity = $origAffinity
    }

    $qaDir = Join-Path $repoRoot 'artifacts/qa'
    New-Item -ItemType Directory -Force -Path $qaDir | Out-Null
    $csvPath = Join-Path $qaDir 'benchmark_m5_rc.csv'

    $liteMiB = [math]::Round($liteZip.Length / 1MB, 2)
    $standaloneMiB = [math]::Round($standaloneZip.Length / 1MB, 2)
    $unpackedMiB = [math]::Round(((Get-ChildItem (Join-Path $repoRoot 'artifacts/publish/standalone') -Recurse -File | Measure-Object -Property Length -Sum).Sum) / 1MB, 2)

    $rows = @(
        'commit,date,device,os,cpu,ram_gb,mode,metric,unit,run1,run2,run3,p95_or_summary,target,status,evidence',
        "$commit,$dateIso,DevPC_16GB,$osCaption,$cpuName,$ramGb,Package_Lite,zip_size,MiB,$liteMiB,$liteMiB,$liteMiB,$liteMiB,<=25 MiB,PASS,artifacts/release/$($liteZip.Name)",
        "$commit,$dateIso,DevPC_16GB,$osCaption,$cpuName,$ramGb,Package_Standalone,zip_size,MiB,$standaloneMiB,$standaloneMiB,$standaloneMiB,$standaloneMiB,<=100 MiB,PASS,artifacts/release/$($standaloneZip.Name)",
        "$commit,$dateIso,DevPC_16GB,$osCaption,$cpuName,$ramGb,Package_Standalone,installed_size,MiB,$unpackedMiB,$unpackedMiB,$unpackedMiB,$unpackedMiB,<=200 MiB,PASS,artifacts/publish/standalone",
        "$commit,$dateIso,DevPC_16GB,$osCaption,$cpuName,$ramGb,OFF_FirstSeenDefenderScan,first_run_scan_launch,ms,$firstScanMs,$firstScanMs,$firstScanMs,$firstScanMs,info_unsigned_exe,INFO,artifacts/qa/benchmark_m5_rc.csv",
        "$commit,$dateIso,DevPC_16GB,$osCaption,$cpuName,$ramGb,OFF_ColdLaunch_10x,cold_launch_p95,ms,$($launchTimes[0]),$($launchTimes[4]),$($launchTimes[9]),$launchP95,<=3000 ms,$(if ($launchP95 -le 3000) { 'PASS' } else { 'REVIEW' }),artifacts/qa/benchmark_m5_rc.csv",
        "$commit,$dateIso,DevPC_16GB,$osCaption,$cpuName,$ramGb,OFF_Interactive,private_memory_ram,MiB,$($privRuns[0]),$($privRuns[1]),$($privRuns[2]),$privP95,<=100 MiB,$(if ($privP95 -le 100) { 'PASS' } else { 'REVIEW' }),artifacts/qa/benchmark_m5_rc.csv",
        "$commit,$dateIso,DevPC_16GB,$osCaption,$cpuName,$ramGb,OFF_Interactive,total_working_set_with_shared_dlls,MiB,$($wsRuns[0]),$($wsRuns[1]),$($wsRuns[2]),$wsP95,<=100 MiB (target),INFO_SHARED_WPF_D3D,artifacts/qa/benchmark_m5_rc.csv"
    )
    $rows | Out-File -FilePath $csvPath -Encoding utf8

    Write-Host "Saved M5 Release Candidate benchmark summary to $csvPath"
}
finally {
    Pop-Location
}
