# ADR-001 — M0 Stack Pinning, NAudio Split Package, Pure WPF Tray, and M1 Pitch Spike Plan

- **Title:** M0 Stack Pinning & Dependency Optimization Decisions
- **Status:** PROPOSED (pending independent review & Owner Gate M0 approval)
- **Date:** 2026-12-09
- **Author:** Antigravity (Primary Developer)

## Problem & Constraints (M0)
Voice Studio targets Windows 11 x64 with strict offline/non-admin behavior, Lite ZIP `<= 25 MiB`, Standalone ZIP `<= 100 MiB`, installed standalone `<= 200 MiB`, cold launch `<= 3 s p95`, RAM OFF `<= 100 MiB`, and `PublishTrimmed=false` (WPF constraint per `docs/09_REFERENCES.md`). We must pin stable dependencies with verified licenses, avoid pulling unused binaries into release artifacts, and prepare an objective pitch spike plan for M1 (`V17`).

## Alternatives & Evidence
1. **Audio dependency (`NAudio` metapackage vs `NAudio.Wasapi`):**
   - `NAudio 3.3.0` (MIT) pulls `NAudio.Core`, `NAudio.Wasapi`, `NAudio.Midi`, and `NAudio.WinMM`.
   - `NAudio.Wasapi 3.3.0` (MIT) pulls only `NAudio.Core 3.3.0` (MIT), while still providing `MMDeviceEnumerator`, modern `WasapiRecorderBuilder`/`WasapiRecorder` and `WasapiPlayerBuilder`/`WasapiPlayer` (which deprecate legacy `WasapiCapture`/`WasapiOut` and provide zero-copy buffers, MMCSS thread priority, and `IAudioClient3` low-latency support), `MediaFoundationReader`, `WaveFileWriter`, and `SmbPitchShiftingSampleProvider`.
2. **UI & Tray (`UseWindowsForms` / 3rd-party UI library vs Pure WPF + P/Invoke):**
   - Enabling `<UseWindowsForms>true</UseWindowsForms>` or adding third-party WPF theme packs increases installed size, working set RAM, and startup time.
   - Pure WPF (`net10.0-windows`) with system fonts (`Segoe UI Variable`/`Segoe UI`) and a lightweight `Shell_NotifyIconW` P/Invoke tray wrapper (M4) keeps dependencies at zero beyond `NAudio.Wasapi`.
3. **Pitch processor spike plan for M1 (`V17`) / M2 (`V06`/`V07`):**
   - `SmbPitchShiftingSampleProvider` (FFT phase vocoder) is built into `NAudio.Core` but typically introduces 43–85 ms algorithmic latency at 48 kHz depending on FFT size/oversampling.
   - Managed zero-alloc TD-PSOLA/WSOLA behind `IPitchProcessor` can potentially achieve ~15–25 ms algorithmic latency for monophonic voice without native C++ DLLs.
   - `Signalsmith Stretch` (C++ MIT, x64 DLL) remains the approved fallback if managed options fail `docs/05_PERFORMANCE.md` latency/CPU/listening gates.

## Decision, Rationale, Impact & Rollback
1. Pin `.NET SDK 10.0.405` (`rollForward: latestPatch`, `allowPrerelease: false`) in `global.json` and `RestorePackagesWithLockFile=true` with `RuntimeIdentifiers=win-x64` in `Directory.Build.props`.
2. Pin `NAudio.Wasapi` `3.3.0` (MIT) directly instead of the full `NAudio` metapackage.
3. Use pure WPF without third-party UI kits or WinForms; plan M4 tray via `Shell_NotifyIconW` P/Invoke.
4. Keep `IPitchProcessor` abstracted in `VoiceStudio.Core` so M1 (`V17`) benchmarks both `SmbPitchShiftingSampleProvider` and a managed TD-PSOLA/WSOLA prototype before any native C++ fallback ADR.
5. **Rollback:** Changing back to full `NAudio` or adding a native DLL requires only a single `.csproj` reference update and a follow-up ADR; no core contracts change.

## Acceptance Tests & Owner Approval
- Verified in M0 via `scripts/build.ps1` (`dotnet restore --locked-mode`), `scripts/test.ps1` (`AudioPackageContractTests`), and `scripts/package.ps1` (Lite & Standalone smoke publish ZIP sizes and 0 PDBs).
- **Owner decision:** PENDING (Gate M0).
