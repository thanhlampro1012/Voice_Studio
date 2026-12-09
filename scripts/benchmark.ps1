$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
Push-Location $repoRoot
try {
    $liteExe = Join-Path $repoRoot 'artifacts/publish/lite/VoiceStudio.App.exe'
    if (-not (Test-Path $liteExe)) {
        Write-Error "Published Lite executable not found at $liteExe. Run scripts/package.ps1 first."
        exit 1
    }

    $os = Get-CimInstance Win32_OperatingSystem
    $cpu = Get-CimInstance Win32_Processor
    $ramGb = [math]::Round($os.TotalVisibleMemorySize / 1MB, 2)
    $commit = (git rev-parse --short HEAD)
    $dateIso = (Get-Date -Format 'yyyy-MM-dd')

    Write-Host '=== Running M0 DSP Benchmark Stub Test ==='
    dotnet test tests/VoiceStudio.Dsp.Tests/VoiceStudio.Dsp.Tests.csproj -c Release --no-build --filter DspBlockBenchmarkStub_StaysWellBelowRealTimeDeadline --logger 'console;verbosity=detailed'
    if ($LASTEXITCODE -ne 0) {
        Write-Error "DSP benchmark stub failed with exit code $LASTEXITCODE"
        exit $LASTEXITCODE
    }

    Write-Host '=== Running 3x Lite OFF-shell Cold Smoke Launch (--smoke-exit) ==='
    $launchTimes = @()
    for ($i = 1; $i -le 3; $i++) {
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        $proc = Start-Process -FilePath $liteExe -ArgumentList '--smoke-exit' -Wait -PassThru
        $sw.Stop()
        if ($proc.ExitCode -ne 0) {
            Write-Error "Smoke launch run $i exited with code $($proc.ExitCode)"
            exit $proc.ExitCode
        }
        $ms = [math]::Round($sw.Elapsed.TotalMilliseconds, 2)
        $launchTimes += $ms
        Write-Host "Run ${i}: ${ms} ms"
    }

    $sorted = $launchTimes | Sort-Object
    $p95 = $sorted[$sorted.Count - 1]

    $qaDir = Join-Path $repoRoot 'artifacts/qa'
    New-Item -ItemType Directory -Force -Path $qaDir | Out-Null
    $csvPath = Join-Path $qaDir 'benchmark_m0_smoke.csv'

    $header = 'commit,date,device,os,cpu,ram_gb,mode,metric,unit,run1,run2,run3,p95_or_summary,target,status,evidence'
    $row = "$commit,$dateIso,DevPC,$($os.Caption),$($cpu.Name.Trim()),$ramGb,OFF_smoke_lite,cold_launch_smoke_exit,ms,$($launchTimes[0]),$($launchTimes[1]),$($launchTimes[2]),$p95,<=3000 ms (10 runs target at M5),SMOKE_OK,artifacts/qa/benchmark_m0_smoke.csv"
    @($header, $row) | Out-File -FilePath $csvPath -Encoding utf8

    Write-Host "Saved M0 smoke benchmark to $csvPath"
}
finally {
    Pop-Location
}
