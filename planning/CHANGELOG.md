# Changelog

## Unreleased
- **M5 Deep Refinement Release Candidate 2 (`0.9.5-rc.2`, `feat/M5-rc2-deep-refinement`) — 2026-12-18 (IN REVIEW):**
  - **DSP & Audio Hardening (Pha A + B):** Added zero-allocation sidechain-driven phase-coherent `VocalDeEsser` (~3.2 kHz dynamic high-shelf taming >4.8 kHz sibilance while preserving <2.2 kHz vowel body) and `SmoothPeakLimiter` (fast-attack envelope gain-rider + `-1.0 dBFS` brickwall ceiling); added `SafeGuard` and eliminated 100% of bare `catch {}` blocks across `Storage`, `Audio`, and `App`; added `RebindRoutesIfLiveAsync` live hot-swapping (`V-08` immediate `ROUTE_LOOP` stop if user introduces a feedback loop while Live), `AuxiliaryPreviewMonitor` (local headphone preview of Karaoke/Soundboard while Mic is `OFF`), `CableLoopbackProbe` (3.5s `CABLE Output` receiver probe), Bluetooth Hands-Free high-latency detection, and `DiagnosticsReportBuilder` (SHA-256 endpoint ID redaction).
  - **Full Bilingual UX & Low-Resolution Polish (Pha C):** Completed 100% live Vietnamese/English localization (`AppStrings` across all 5 tabs, Quick Check, Onboarding, Health Check, and Tray menu), 4-step persistent Onboarding bar + independent `Test Mic Level` button, clickable `CLIP (N) ✕` reset badge, `Alt+1..5` & `Ctrl+Shift+C` keyboard shortcuts, `ReduceMotion` toggle, recording metadata summaries, and `1024x640` `WorkArea`-clamped scrollable layout for `1366x768` (`125%–200%` DPI).
  - **Expanded Verification, Lite Launcher & Automated SBOM (Pha D):** Added 15 new automated tests (**`70/70` tests PASS**: `31` Core, `22` DSP, `17` Integration/ViewModel), added `Launch_VoiceStudio.cmd` `.NET 10 Desktop Runtime` checker for Lite edition, and automated SPDX 2.3 `sbom.spdx.json` generation in `scripts/package.ps1` (`Lite ZIP 0.73 MiB`, `Standalone ZIP 60.86 MiB`, cold launch `p95 = 2.04 s`, `OFF` Private RAM `83.2–86.6 MiB`, 60-min drift soak `0 B` heap allocation).
- **M5 Release Candidate (`0.9.0-rc.1`, `V14` + `V15`) — 2026-12-18 (IN REVIEW):**
  - Added 60-minute equivalent (`172,800,000` samples) dual-route clock-drift soak test (`0` underruns, `0` overruns, `0 B` heap allocation), 4-mode DSP real-time budget tests, and 20x session/QuickCheck memory cycle tests (`55/55` automated tests PASS).
  - Optimized low-spec memory & cold launch: eliminated 85 B/hop string/record allocation in `YinPitchCorrector`, deferred `KaraokeBackingEngine` / `BoundedEchoEffect` / `StudioShortReverb` buffer allocations while `OFF`, skipped APO `IAudioClient` driver loading during `OFF` dropdown enumeration, and enabled Workstation GC — cutting steady cold launch from `~2.03 s` down to `~1.01 s` (`p95 = 2.02 s <= 3.0 s`) and keeping `OFF` Private Memory at `85.1–98.2 MiB` (`<= 100 MiB`).
  - Packaged `VoiceStudio-0.9.0-rc.1-win-x64-lite.zip` (`0.71 MiB`) and `VoiceStudio-0.9.0-rc.1-win-x64-standalone.zip` (`60.84 MiB`, unpacked `141.29 MiB`) with `QUICKSTART_VI.md`, `THIRD_PARTY_NOTICES.md`, `assets/sounds/*`, `0` PDBs, and `SHA256SUMS.txt`.
- **M4 (`V12`, `V13`, `V18`) — 2026-12-18 (IN REVIEW):**
  - Implemented `KaraokeBackingEngine` (streaming WAV/MP3 + ring-only seek) and `LrcDocument` (`<= 512 KiB` safe LRC parser & timeline lookup).
  - Implemented `QuickCheckController` (`<= 10 s` `3.66 MiB` RAM-only Dry/Wet A/B capture with immediate mic release before replay and Virtual Cable block) and `AudioHealthCheckService`.
  - Built full 5-tab Studio WPF UI (Dark/Light themes, Vietnamese/English instant switch, 16 FPS auto-pausing meters, onboarding, `.wav.partial` recovery UI, Win32 `Shell_NotifyIconW` system tray, `RegisterHotKey` global hotkey, `HKCU` startup opt-in, and Windows Lock/Sleep auto-stop).
- **M3 (`V09`, `V10`, `V11`) — 2026-12-18 (IN REVIEW):**
  - Implemented `RouteMixMatrix` (3 independent routes with opt-in flags & per-route `-1 dBFS` soft-shoulder limiter), `VirtualCableAdvisor`, crash-safe `WavFileRecorder` (`.wav.partial` + salvage recovery + disk-full guard), `RecordingPreviewPlayer`, `RecordingIndexStore`, and 3 mathematically synthesized original Soundboard clips (`chime.wav`, `clap.wav`, `beep.wav` + `PROVENANCE.md` + `SoundboardEngine` `MaxPolyphony=3`).
- **M2 (`V05`, `V06`, `V07`, `V08`) — 2026-12-18 (IN REVIEW):**
  - Implemented zero-allocation `VoiceDspGraph` (smoothed gain, 80 Hz HPF, RMS noise gate with hysteresis, `YinPitchCorrector` 70–500 Hz F0 scale quantizer, `WsolaPitchProcessor`, Robot ring-mod, Radio band-pass, 3-band RBJ EQ, soft-knee vocal compressor, bounded damped echo, short vocal reverb, latency-aligned A/B bypass crossfade, 10 ms linear MasterMute, and `-1 dBFS` brickwall limiter).
  - Implemented 6 read-only `FactoryPresets` and UUID-isolated `JsonPresetStore` (`<= 256 KiB` cap, Vietnamese Unicode names, corrupt file quarantine).
- **M1 (`V02`, `V03`, `V04`, `V17`) — 2026-12-18 (IN REVIEW):**
  - Implemented `WasapiDeviceService` (endpoint enumeration + async hotplug notifications), `WasapiAudioSession` (shared-mode event-driven MMCSS `"Pro Audio"` capture/render), lock-free `SpscFloatRingBuffer`, 4-point Hermite `AdaptiveResampler` (`±0.5%` PI drift compensation), `PcmFormatConverter`, `RoutingValidator`, and `ADR-002` comparing `WsolaPitchProcessor` (`17.58 ms`) vs `SmbPitchProcessor` (`32.00 ms`).
- **M0 (`0.1.0-m0`, `V00` + `V01`) — 2026-12-09 (IN REVIEW):**
  - Initialized `.NET 10 LTS` (`10.0.405`) solution `VoiceStudio.sln` (`Core`, `Dsp`, `Storage`, `Audio`, `App` WPF OFF shell, `Core.Tests`, `Dsp.Tests`, `Integration.Tests`).
  - Pinned `NAudio.Wasapi 3.3.0` (MIT, pulls `NAudio.Core 3.3.0` MIT) with `packages.lock.json` (`win-x64`), `THIRD_PARTY_NOTICES.md`, `ADR-001`, PowerShell build/test/package/benchmark scripts, and GitHub Actions Windows CI.
  - Verified Release locked-mode build (0 warnings/errors), 17/17 deterministic tests, smoke packaging (`Lite ZIP 0.52 MiB`, `Standalone ZIP 60.65 MiB`), Unicode-path launch, and single-instance clean exit. Hardware/clean-PC gates remain `NOT RUN`.
- Tài liệu thiết kế MVP v1.0, 09/12/2026.
- Chưa có implementation; chưa chạy test ứng dụng.

## 2.0 — 2026-12-09 (blueprint only)
- Unified equal authority instructions, GEMINI.md + codex.md, refreshed CLAUDE.md/AGENTS.md and agent workflow.
- Added F-V11: Nghe thử A/B + health check đường âm thanh; V17/V18 and V-17/V-18; traceability, QA gates and beta template.
- Clarified hardware feasibility, size/quality budgets and packaging; added validation script and audit. No app code or runtime benchmark yet.

## 3.0 — 2026-12-09 (blueprint only)
- Antigravity primary developer; Codex and Claude Code independent reviewer/fixer, equal technical authority. Owner controls scope, integration approval and release.
- Added explicit claim-based bugfix, independent review on candidate/integrated SHA, role-specific prompts, review report and role manifest; updated roadmap, rules, release, gates, validator.
- MVP features, technology, budgets, backlog and acceptance IDs unchanged from v2. No application implementation or hardware benchmark performed.
