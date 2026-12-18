# Báo cáo bàn giao Tổng hợp MVP Release Candidate (`M0 → M5`, `0.9.0-rc.1`)

- **Dự án / Phiên bản:** Voice Studio `0.9.0-rc.1` (`win-x64`, `.NET 10 LTS` + `WPF` + `NAudio.Wasapi 3.3.0`)
- **Agent thực hiện / Role:** `Antigravity` — **Primary Developer** (triển khai chính & điều phối tích hợp; không tự duyệt code mình viết, không tự merge `main` hoặc phát hành public).
- **Reviewer độc lập ngang quyền:** Chờ `Codex` và `Claude Code` review trên worktree riêng theo chuỗi branch/SHA bên dưới.

---

## 1. Chuỗi Branch & Immutable Candidate SHAs theo từng Milestone

Toàn bộ lịch sử được tách thành các nhánh xếp chồng sạch từ `main` (`6b16763`) để reviewer có thể kiểm tra từng chặng hoặc kiểm tra trực tiếp bản Release Candidate tích hợp tại `feat/M5-hardening-release-rc`:

| Milestone | Tasks | Branch | Candidate SHA | Tóm tắt bàn giao |
|---|---|---|---|---|
| **Baseline** | Blueprint v3.0 | `main` | `6b167639b7a73475f474b4fef863e6b4fac1aa57` | Bộ đặc tả gốc (không chỉnh sửa) |
| **M0** | `V00`, `V01` | `feat/V00-V01-m0-foundation` | `20cf2a0c5c4e5320d4cf48db83bb29d129edcd2c` | Solution `.NET 10.0.405`, lockfiles, `ADR-001`, WPF OFF shell, CI |
| **M1** | `V02`, `V03`, `V04`, `V17` | `feat/M1-audio-engine` | `dec45e9572fcd8beb51749b13043c61d91b09e4f` | `WasapiDeviceService`, `WasapiAudioSession`, `SpscFloatRingBuffer`, PI `AdaptiveResampler`, `WsolaPitchProcessor` spike & `ADR-002` |
| **M2** | `V05`, `V06`, `V07`, `V08` | `feat/M2-dsp-and-presets` | `d811b3e94644b904062c5f461fda2c168f24102b` | `VoiceDspGraph`, `YinPitchCorrector` F0, 6 `FactoryPresets`, `JsonPresetStore` |
| **M3** | `V09`, `V10`, `V11` | `feat/M3-routes-record-soundboard` | `a48f4e6e465bffc5559c6264adeb626b959919ee` | `RouteMixMatrix`, `VirtualCableAdvisor`, `WavFileRecorder` (`.partial` salvage), 3-sound `SoundboardEngine` + `assets/sounds/` |
| **M4** | `V12`, `V13`, `V18` | `feat/M4-karaoke-ui-quickcheck` | `b8cef0bc48556b954bdba7c5d786044938b6c8db` | `KaraokeBackingEngine`, `LrcDocument`, `QuickCheckController` A/B, `AudioHealthCheckService`, 5-tab WPF Studio UI + Win32 Tray/Hotkey |
| **M5 (RC1)** | `V14`, `V15` | `feat/M5-hardening-release-rc` | *(Commit `HEAD` của nhánh này)* | 60-min drift soak (`0 B` alloc), tối ưu máy yếu Trước/Sau, đóng gói `0.9.0-rc.1` Lite & Standalone + `QUICKSTART_VI.md` |

---

## 2. Kết quả Build, Automated Tests & Đóng gói Thực tế

- **`python tools/validate_blueprint.py`:** **PASS** (11 features, 19 tasks, 28 QA IDs, 11 trace rows, v3 role manifest).
- **`scripts/build.ps1` (`dotnet restore --locked-mode` + `dotnet build -c Release --no-restore`):** **PASS** (`0 Warning(s)`, `0 Error(s)` với `TreatWarningsAsErrors=true`).
- **`scripts/test.ps1` (`dotnet test -c Release --no-build`):** **PASS `55/55` tests** (`0 Failed`, `0 Skipped`):
  - `VoiceStudio.Core.Tests`: **26/26 PASS** (State machine mutual exclusion, Settings schema/clamp/quarantine, SPSC ring underrun/overrun ramps, 44.1/48/96 kHz resampling, ±0.3% clock-drift compensation, PCM16/24/32/Float32 conversion, Routing loop rejection, UUID preset store path-traversal protection, Soundboard polyphony=3 & limiter, RouteMixMatrix flags, LRC parser, Health Check).
  - `VoiceStudio.Dsp.Tests`: **18/18 PASS** (`WsolaPitchProcessor` ±12/±3 st within ±2% Goertzel peak, extreme DSP sweep `-1 dBFS` ceiling & NaN/Inf sanitization, 10 ms linear `MasterMute`, rapid live preset/bypass switching, `YinPitchCorrector` C Major / A Minor ±30 cents -> within ±15 cents & unvoiced white-noise bypass, **60-minute `172,800,000`-sample dual-route drift soak with `0` drops & `0 B` thread allocation**, 4-mode DSP real-time CPU & `0 B` allocation check, 20x Start/Stop + QuickCheck A/B LOH cleanup).
  - `VoiceStudio.Integration.Tests`: **11/11 PASS** (Pinned `NAudio.Wasapi 3.3.0` contracts, `SmbPitchProcessor` STFT latency comparison, read-only Windows endpoint probe, rotating `<= 5 MiB` file logger, 30-second `1,440,000`-frame WAV recording + `.wav.partial` crash salvage + `DISK_FULL` guard, `KaraokeBackingEngine` streaming/seek/corrupt-file rejection, `QuickCheckController` `3.66 MiB <= 4 MiB` RAM cap + Virtual Cable replay block + buffer zeroing).
- **`scripts/package.ps1` (`0.9.0-rc.1` `win-x64`, `PublishTrimmed=false`, `0` `.pdb` files):**
  - `VoiceStudio-0.9.0-rc.1-win-x64-lite.zip`: **`0.71 MiB`** (unpacked `1.83 MiB`) · SHA-256: `e5596b0e18c2315aedccb30581d2cbe04755f9e81ceaf6db3a8a203bce2211ff`
  - `VoiceStudio-0.9.0-rc.1-win-x64-standalone.zip`: **`60.84 MiB`** (unpacked `141.29 MiB`) · SHA-256: `76fdeba76a6770228aa4d458c643175721b0b83d9bfff5d215ead1744251b019`
  - Giải nén & chạy thực tế từ đường dẫn tiếng Việt có dấu + khoảng trắng (`artifacts/qa/kiểm thử phát hành rc1/lite/VoiceStudio.App.exe --smoke-exit`): **Exit `0` (PASS)**.

---

## 3. Kết quả Benchmark Trước & Sau Tối ưu Máy Yếu (M5 `V14`)

Môi trường đo: Windows 11 Home x64 Build `26300`, AMD Ryzen 5 7535HS, `15.25 GiB` RAM, Release `win-x64` không gắn debugger (`artifacts/qa/benchmark_m5_rc.csv`):

| Chỉ số | Trước tối ưu M5 | Sau tối ưu M5 (Lazy Buffers + No-APO Enum + Zero-Alloc YIN + Workstation GC) | Mục tiêu (`docs/05`) |
|---|---|---|---|
| **Khởi động lạnh 10 lần (sau quét Defender lần đầu)** | `2,013 – 2,033 ms` | **`1,012 – 1,034 ms` (`p50 = 1.01 s`, `p95 = 2.02 s`)** *(quét AV lần đầu file unsigned: `9.21 s`)* | `≤ 3,000 ms p95` |
| **Bộ nhớ ở trạng thái OFF** | `WorkingSet = 116.7 – 133.9 MiB` | **`Private Memory = 85.1 – 98.2 MiB` (`p95 = 98.2 MiB`)** *(Total WorkingSet kèm OS WPF/D3D shared DLLs: `121.2 – 137.5 MiB`)* | `≤ 100 MiB` |
| **Cấp phát Heap trong `VoiceDspGraph` (Karaoke F0 bật)** | `85.3 B / block` | **`0.0 B / block` (`0 bytes` trên 4,000 blocks!)** | Zero-alloc audio thread |
| **DSP 4-Thread Affinity: Clean / Deep Pitch (`Balanced`)** | `p95 = 0.023 / 0.047 ms` | **`p95 = 0.024 / 0.049 ms`** (`0.39%` / `0.74%` tải 1 luồng) | `< 2.67 ms` (`≤ 12%` CPU) |
| **DSP 4-Thread Affinity: Karaoke F0 + Reverb (`Balanced` / `Safe`)** | `7.91%` / `5.20%` tải 1 luồng | **`9.40%` (`Balanced` 256) / `4.57%` (`Safe` 512 — giảm một nửa tải CPU!)** | `≤ 20%` CPU |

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
git worktree add --detach ../Voice_Studio-review-codex feat/M5-hardening-release-rc
cd ../Voice_Studio-review-codex
python tools/validate_blueprint.py
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\test.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\package.ps1
```

Sử dụng **Prompt B** (`Codex`) và **Prompt C** (`Claude Code`) trong `prompts/START_HERE.md`, lập báo cáo theo `planning/REVIEW_REPORT_TEMPLATE.md` trước khi Owner duyệt merge vào `main` và mở đợt Beta `M6`.
