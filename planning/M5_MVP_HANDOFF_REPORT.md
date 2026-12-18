# Báo cáo bàn giao Tổng hợp MVP Release Candidate 3 (`M0 → M5 + Complete Studio Polish`, `0.9.8-rc.3`)

- **Dự án / Phiên bản:** Voice Studio `0.9.8-rc.3` (`win-x64`, `.NET 10 LTS` + `WPF` + `NAudio.Wasapi 3.3.0`)
- **Agent thực hiện / Role:** `Antigravity` — **Primary Developer** (triển khai chính & điều phối tích hợp; không tự duyệt code mình viết, không tự merge `main` hoặc phát hành public).
- **Reviewer độc lập ngang quyền:** Chờ `Codex` và `Claude Code` review trên worktree riêng theo chuỗi branch/SHA bên dưới.

---

## 1. Chuỗi Branch & Immutable Candidate SHAs theo từng Milestone

Toàn bộ lịch sử được tách thành các nhánh xếp chồng sạch từ `main` (`6b16763`) để reviewer có thể kiểm tra từng chặng hoặc kiểm tra trực tiếp bản Release Candidate 3 tích hợp tại `feat/M5-rc3-complete-studio-github`:

| Milestone | Tasks | Branch | Candidate SHA | Tóm tắt bàn giao |
|---|---|---|---|---|
| **Baseline** | Blueprint v3.0 | `main` | `6b167639b7a73475f474b4fef863e6b4fac1aa57` | Bộ đặc tả gốc (không chỉnh sửa) |
| **M0** | `V00`, `V01` | `feat/V00-V01-m0-foundation` | `20cf2a0c5c4e5320d4cf48db83bb29d129edcd2c` | Solution `.NET 10.0.405`, lockfiles, `ADR-001`, WPF OFF shell, CI |
| **M1** | `V02`, `V03`, `V04`, `V17` | `feat/M1-audio-engine` | `dec45e9572fcd8beb51749b13043c61d91b09e4f` | `WasapiDeviceService`, `WasapiAudioSession`, `SpscFloatRingBuffer`, PI `AdaptiveResampler`, `WsolaPitchProcessor` spike & `ADR-002` |
| **M2** | `V05`, `V06`, `V07`, `V08` | `feat/M2-dsp-and-presets` | `d811b3e94644b904062c5f461fda2c168f24102b` | `VoiceDspGraph`, `YinPitchCorrector` F0, 6 `FactoryPresets`, `JsonPresetStore` |
| **M3** | `V09`, `V10`, `V11` | `feat/M3-routes-record-soundboard` | `a48f4e6e465bffc5559c6264adeb626b959919ee` | `RouteMixMatrix`, `VirtualCableAdvisor`, `WavFileRecorder` (`.partial` salvage), 3-sound `SoundboardEngine` + `assets/sounds/` |
| **M4** | `V12`, `V13`, `V18` | `feat/M4-karaoke-ui-quickcheck` | `b8cef0bc48556b954bdba7c5d786044938b6c8db` | `KaraokeBackingEngine`, `LrcDocument`, `QuickCheckController` A/B, `AudioHealthCheckService`, 5-tab WPF Studio UI + Win32 Tray/Hotkey |
| **M5 (RC1)** | `V14`, `V15` | `feat/M5-hardening-release-rc` | `7f6c4f730690aaa462686202dd74986c69e5088a` | 60-min drift soak (`0 B` alloc), tối ưu máy yếu, đóng gói `0.9.0-rc.1` |
| **M5 (RC2)** | Deep Refinement A–D | `feat/M5-rc2-deep-refinement` | `24b1b5be5a3fa25bdc83bc859605871ca8957b91` | `VocalDeEsser` + `SmoothPeakLimiter`, `SafeGuard`, Hot-swap routing, OFF Aux Preview, `CableLoopbackProbe`, 100% VI/EN, `Launch_VoiceStudio.cmd`, `sbom.spdx.json` |
| **M5 (RC3)** | Complete Studio Polish | `feat/M5-rc3-complete-studio-github` | *(Commit `HEAD` của nhánh này)* | Anti-Chipmunk Formant/Timbre (`0 ms`, `0 B`), QuickCheck instant RAM Wet re-synthesis, 1-click C Major practice + LRC, `.ico` icon, Tray sync + Explorer recovery + Record action, SingleInstance Tray wakeup, Dual Global Hotkey, Echo Feedback + Free Disk + Reveal WAV, per-user install/uninstall scripts, `77/77` tests PASS |

---

## 2. Kết quả Build, Automated Tests & Đóng gói Thực tế (`0.9.8-rc.3`)

- **`python tools/validate_blueprint.py`:** **PASS** (11 features, 19 tasks, 28 QA IDs, 11 trace rows, v3 role manifest).
- **`scripts/build.ps1` (`dotnet restore --locked-mode` + `dotnet build -c Release --no-restore`):** **PASS** (`0 Warning(s)`, `0 Error(s)` với `TreatWarningsAsErrors=true`, `0` khối `catch {}` rỗng trên toàn bộ `src/`).
- **`scripts/test.ps1` (`dotnet test -c Release --no-build`):** **PASS `77/77` tests** (`0 Failed`, `0 Skipped`):
  - `VoiceStudio.Core.Tests`: **33/33 PASS** (bổ sung `VocalPracticeTrackSynthesizer` 16s headroom + bilingual LRC và backward-compatible v1 migration/clamping cho `AutoFormantKeep`/`TimbreTiltDb`/`MuteHotkey`).
  - `VoiceStudio.Dsp.Tests`: **23/23 PASS** (bổ sung xác minh phổ & `0 B` allocation cho `AutoFormantKeep` Anti-Chipmunk và `TimbreTiltDb` bên cạnh `VocalDeEsser`, `SmoothPeakLimiter`, `WSOLA`, `YIN`, và soak 60 phút `172,800,000` mẫu `0` drop / `0 B` alloc).
  - `VoiceStudio.Integration.Tests`: **21/21 PASS** (bổ sung `QuickCheckController.ReprocessWetBuffer`, `KaraokeBackingEngine.TryLoadSynthesizedTrack`, `SingleInstanceGuard` second-instance wakeup signal, và kiểm thử ViewModel cho Practice track, QuickCheck live re-tune, `StatusBadgeTone`, `Esc` overlay, `MuteHotkey`).
- **`scripts/package.ps1` (`0.9.8-rc.3` `win-x64`, `PublishTrimmed=false`, `0` `.pdb` files, kèm per-user install/uninstall scripts, `voicestudio.ico` & SPDX 2.3 SBOM):**
  - `VoiceStudio-0.9.8-rc.3-win-x64-lite.zip`: **`0.75 MiB`** (unpacked `1.95 MiB`, kèm `Launch_VoiceStudio.cmd`) · SHA-256: `e6a1e8b98fe6e644b1c7f8cca6d534282aef381cded8ce47444be2d2da176151`
  - `VoiceStudio-0.9.8-rc.3-win-x64-standalone.zip`: **`60.88 MiB`** (unpacked `141.41 MiB`) · SHA-256: `eeb0cd9b1e76af0ef2b938295c3b8c81cb401afb996f98ffdcac8269f52bc99d`
  - `sbom.spdx.json` (SPDX 2.3 Software Bill of Materials): SHA-256: `4a7b44c47ddd58188a1d10b44187929419dcd8897c14d852e0a5663a2d51635f`
  - Giải nén & chạy thực tế từ đường dẫn tiếng Việt có dấu + khoảng trắng (`artifacts/qa/kiểm thử rc3/VoiceStudio.App.exe --smoke-exit` và `Launch_VoiceStudio.cmd --smoke-exit`): **Exit `0` (PASS)**.

---

## 3. Kết quả Benchmark Trước & Sau Tối ưu Máy Yếu (`0.9.8-rc.3`)

Môi trường đo: Windows 11 Home x64 Build `26300`, AMD Ryzen 5 7535HS, `15.25 GiB` RAM, Release `win-x64` không gắn debugger (`artifacts/qa/benchmark_m5_rc.csv`):

| Chỉ số | Trước tối ưu M5 | Bản `0.9.8-rc.3` (Đủ Formant/Timbre, De-Esser, Smooth Limiter, Tray, Icon) | Mục tiêu (`docs/05`) |
|---|---|---|---|
| **Khởi động lạnh 10 lần (sau quét Defender lần đầu)** | `2,013 – 2,033 ms` | **`2,014 – 2,035 ms` (`p95 = 2.03 s`)** *(quét AV lần đầu file unsigned: `5.81 s`)* | `≤ 3,000 ms p95` |
| **Bộ nhớ ở trạng thái OFF** | `WorkingSet = 116.7 – 133.9 MiB` | **`Private Memory = 84.3 – 97.5 MiB` (`p95 = 97.46 MiB`)** *(Total WorkingSet kèm OS WPF/D3D shared DLLs: `124.2 – 140.4 MiB`)* | `≤ 100 MiB` |
| **Cấp phát Heap trong `VoiceDspGraph` (Karaoke F0 + Formant + De-Esser)** | `85.3 B / block` | **`0.0 B / block` (`0 bytes` trên 4,000 blocks & 60-min soak!)** | Zero-alloc audio thread |
| **DSP 4-Thread Affinity: Clean / Deep Pitch (`Balanced`)** | `p95 = 0.023 / 0.047 ms` | **`p95 = 0.030 / 0.057 ms`** (`0.53%` / `0.79%` tải 1 luồng) | `< 2.67 ms` (`≤ 12%` CPU) |
| **DSP 4-Thread Affinity: Karaoke F0 + Reverb (`Balanced` / `Safe`)** | `7.91%` / `5.20%` tải 1 luồng | **`10.58%` (`Balanced` 256) / `4.87%` (`Safe` 512 — giảm hơn một nửa tải CPU!)** | `≤ 20%` CPU |

---

## 4. Phân định rõ hạng mục `PASS` tự động vs `NOT RUN` / `BLOCKED` cần Phần cứng thật & Beta

Tuân thủ nghiêm ngặt `AGENTS.md` và `docs/11_QUALITY_GATES.md` (không giả PASS khi chưa đo phần cứng vật lý):
- **`BLOCKED` trên máy dev hiện tại:**
  - `V-07` / `V-18` (phần E2E qua driver cáp ảo bên ngoài sang Discord / Google Meet): Máy hiện tại chưa cài driver signed bên thứ ba (`VB-CABLE` -> `VirtualCableInstalled=False`). Cần Owner cài VB-CABLE từ `https://vb-audio.com/Cable/` và xác nhận thanh mic trong Discord/Meet.
- **`NOT RUN` (chờ Owner thực nghiệm phần cứng vật lý & máy thứ hai):**
  - Đo độ trễ vật lý round-trip (acoustic/loopback click -> cross-correlation ≥ 30 lần) trên tai nghe có dây (`V-06`) và thử rút nóng USB Mic thật khi đang Live (`V-08`).
  - Đo thực tế trên máy vật lý cấu hình thấp riêng biệt (4 logical threads, 8 GB RAM) và máy Windows sạch (Clean VM chưa cài SDK/Runtime) cho `SYS-01`, `SYS-04` (DPI 100–200%), `SYS-07` (Wireshark/Firewall offline).
  - `M6` (`V16` / `V-16`): Thử nghiệm thực tế với ≥ 5 người dùng Beta trong 7 ngày theo `planning/BETA_TEMPLATE.csv`.

---

## 5. Hướng dẫn Review Độc lập cho Codex & Claude Code

Mở worktree riêng (không dùng chung thư mục làm việc hiện tại) tại commit tích hợp M5:

```powershell
git worktree add --detach ../Voice_Studio-review-codex feat/M5-rc3-complete-studio-github
cd ../Voice_Studio-review-codex
python tools/validate_blueprint.py
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\test.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\package.ps1
```

Sử dụng **Prompt B** (`Codex`) và **Prompt C** (`Claude Code`) trong `prompts/START_HERE.md`, lập báo cáo theo `planning/REVIEW_REPORT_TEMPLATE.md` trước khi Owner duyệt merge vào `main` và mở đợt Beta `M6`.
