# Voice Studio — Phòng thu giọng nói thời gian thực nhẹ, miễn phí, Offline cho Windows

**Phiên bản hiện tại:** `0.9.0-rc.1` (Release Candidate `M0 → M5` hoàn thiện tính năng P0, đang ở trạng thái `IN REVIEW` chờ review độc lập & kiểm thử phần cứng vật lý) · **Nền tảng:** Windows 11 x64 · **Stack:** `.NET 10 LTS` + `WPF` + `NAudio.Wasapi 3.3.0`.

## Giá trị cốt lõi & Điểm khác biệt
Voice Studio là phòng thu giọng nói thời gian thực nhỏ gọn dành cho người gọi Discord/Google Meet, học sinh sinh viên, gamer và người hát Karaoke tại nhà:
- **100% Miễn phí & Offline (Zero Cloud / Zero Telemetry):** Không đăng nhập, không thu phí thuê bao, không gửi âm thanh hay dữ liệu cá nhân ra mạng, chạy quyền người dùng thường (`asInvoker`, non-admin).
- **Siêu nhẹ cho cả máy cấu hình thấp:** Gói `Lite ZIP` chỉ **`0.71 MiB`** (giải nén `1.83 MiB`), gói `Standalone ZIP` (kèm sẵn runtime `.NET 10`) **`60.84 MiB`**; khởi động lạnh **`~1.01 giây`**, luồng xử lý DSP thời gian thực cấp phát **`0 byte` bộ nhớ heap** trong suốt bài kiểm thử soak 60 phút.
- **Đầy đủ tính năng P0 (`F-V01` → `F-V11`):**
  - **6 Factory Presets + Lưu Preset cá nhân:** `Clean`, `Deep (-3 st)`, `Bright (+3 st)`, `Robot (Ring Mod)`, `Radio (Band-pass)`, `Karaoke` + tinh chỉnh trực tiếp Input Gain, Noise Gate, Pitch `±12 st`, 3-Band EQ, Vocal Compressor, Echo, Reverb, A/B Bypass mượt không click, Nhập/Xuất JSON.
  - **Nghe thử A/B 10 giây trong RAM (`Quick Check`) & Kiểm tra sức khỏe đường âm thanh (`Health Check`):** Thu đồng thời giọng Gốc (Dry) và Đã xử lý (Wet) tối đa 10 giây (`~3.66 MiB` RAM), tự tắt và nhả Mic ngay trước khi phát lại qua tai nghe, không lưu đĩa, không rò tiếng sang Discord/Cable.
  - **Karaoke & Chỉnh cao độ đơn âm (Monophonic Pitch Correction):** Phát nhạc nền `.wav`/`.mp3` streaming tốn ít RAM, đồng bộ lời bài hát `.lrc`, dò cao độ `YIN (CMNDF)` kết hợp dịch cao độ `WSOLA` theo khóa/thang âm (`Chromatic`, `Major`, `Natural Minor`), tự động bỏ qua âm vô thanh.
  - **Soundboard bản quyền sạch & Ghi âm WAV chống mất dữ liệu:** 3 hiệu ứng tổng hợp toán học gốc (`Chime`, `Clap`, `Beep`) giới hạn đa âm an toàn; ghi âm WAV PCM 16-bit dùng tệp tạm `.wav.partial` hỗ trợ khôi phục 1-click nếu mất điện/tắt đột ngột.
  - **Định tuyến độc lập 3 đường & Hỗ trợ Virtual Mic:** Tách riêng `Monitor` (tai nghe), `Virtual Cable` (Discord/Meet qua driver ngoài như VB-CABLE) và `Recording`, chặn vòng lặp feedback (`ROUTE_LOOP`), có System Tray Win32 thuần (`Shell_NotifyIconW`), Global Hotkey và giao diện Song ngữ Việt/Anh + Dark/Light.

---

## Kiến trúc kỹ thuật (`src/` & `tests/`)

```text
WPF Studio UI + Win32 Tray/Hotkey (VoiceStudio.App)
   │  Immutable Settings Snapshot / 16 FPS Decimated Meter Poll
   ▼
WasapiAudioSession (VoiceStudio.Audio — Shared Event-Driven WASAPI + MMCSS "Pro Audio")
   ├── WasapiRecorder (Zero-Copy Span) ──► Lock-Free SPSC Capture Ring
   └── Dedicated DSP Worker Thread (Balanced: 256 samples / Safe: 512 samples @ 48 kHz)
         ├── AdaptiveResampler (4-point Hermite + Bounded ±0.5% PI Clock-Drift Control)
         ├── VoiceDspGraph (VoiceStudio.Dsp — 0 B/block heap allocation)
         │     Gain -> 80Hz HPF -> RMS Gate -> YIN F0 + Dual-Head WSOLA Pitch (17.6 ms)
         │     -> Robot/Radio -> 3-Band RBJ EQ -> Soft-Knee Comp -> Echo/Reverb -> -1 dBFS Limiter
         └── RouteMixMatrix (+ Streaming KaraokeBackingEngine & 3-Voice SoundboardEngine)
               ├──► Monitor SPSC Ring  ──► WasapiPlayer (Headphones, default OFF)
               ├──► Cable SPSC Ring    ──► WasapiPlayer (External Virtual Cable, default OFF)
               └──► Recorder SPSC Ring ──► WavFileRecorder (.wav.partial -> atomic .wav)
```

---

## Số đo kiểm chứng thực tế trên bản `0.9.0-rc.1` (Release `win-x64`)
*Môi trường đo phát triển: Windows 11 Home x64 (Build 26300), Ryzen 5 7535HS, 15.25 GiB RAM, `.NET 10.0.16` (DSP đo ở chế độ khóa `ProcessorAffinity = 4 threads` mô phỏng laptop 4 luồng; kiểm thử loopback vật lý và máy 8 GB riêng biệt xem trong `planning/M5_MVP_HANDOFF_REPORT.md`).*

| Hạng mục | Kết quả đo thực tế (`0.9.0-rc.1`) | Ngân sách mục tiêu (`docs/05`) |
|---|---|---|
| **Gói Lite ZIP** (cần .NET Desktop Runtime 10) | **`0.71 MiB`** (giải nén `1.83 MiB`) | `≤ 25 MiB` |
| **Gói Standalone ZIP** (chạy ngay không cần cài gì) | **`60.84 MiB`** (giải nén `141.29 MiB`) | `≤ 100 MiB` (`≤ 200 MiB` unpacked) |
| **Khởi động lạnh (10 lần, OFF shell 5-tab)** | **`p50 = 1.01 s`, `p95 = 2.02 s`** | `≤ 3.0 s p95` |
| **RAM ở trạng thái OFF** | **`85.1 – 98.2 MiB`** Private (`121–137 MiB` WorkingSet kèm OS WPF/D3D DLLs) | `≤ 100 MiB` |
| **Độ trễ thuật toán Pitch `WSOLA`** | **`17.58 ms`** (`844` mẫu @ 48 kHz — thấp hơn `32.0 ms` của STFT) | Phục vụ tổng round-trip `≤ 120 ms` |
| **Tải DSP 4-luồng: Clean / Deep Pitch (`Balanced`)** | `p95 = 0.024 ms` / `0.049 ms` mỗi khối `5.33 ms` (**`< 0.8%` 1 luồng, `0 B` alloc**) | `≤ 12%` CPU |
| **Tải DSP 4-luồng: Karaoke F0 + Reverb (`Balanced` / `Safe`)** | `p95 = 1.06 ms` (`9.4%` 1 luồng) / **`p95 = 0.90 ms` (`4.6%` 1 luồng ở Safe), `0 B` alloc** | `≤ 20%` CPU |
| **Mô phỏng Soak 60 phút lệch xung nhịp `±0.25%`** | `172,800,000` mẫu · **`0` Underrun · `0` Overrun · `0 B` cấp phát** | Không rò rỉ, hàng đợi ổn định |

---

## Lệnh Build, Kiểm thử & Đóng gói (PowerShell 5.1+)

```powershell
# 1. Kiểm tra tính toàn vẹn của bộ đặc tả & traceability
python tools/validate_blueprint.py

# 2. Khôi phục gói theo lockfile & Build Release (TreatWarningsAsErrors=true)
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1

# 3. Chạy toàn bộ 55 bài kiểm thử tự động (Unit + DSP FFT/YIN/Soak + Integration)
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\test.ps1

# 4. Đóng gói Lite ZIP + Standalone ZIP (0 PDB) & tạo bảng băm SHA256SUMS.txt
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\package.ps1

# 5. Chạy bộ đo Benchmark khởi động lạnh, RAM và DSP 4-thread affinity
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\benchmark.ps1
```

---

## Quy trình đa Agent & Trạng thái Gate hiện tại (v3.0)
- **Antigravity (Primary Developer):** Đã hoàn thành triển khai tuần tự các nhánh `M0` → `M5` (`55/55` automated tests PASS, đóng gói RC `0.9.0-rc.1`).
- **Codex & Claude Code (Independent Reviewers / Fixers ngang quyền):** Xem hướng dẫn tạo worktree review độc lập và danh sách commit SHA từng chặng tại `planning/M5_MVP_HANDOFF_REPORT.md` và `prompts/START_HERE.md`.
- **Owner Gate & Kiểm thử phần cứng thật:** Các bài đo độ trễ vật lý round-trip bằng thiết bị ngoài, thử nghiệm gọi Discord/Meet qua VB-CABLE đã cài, máy Windows sạch (Clean VM) và thử nghiệm 5 người dùng Beta (`M6` / `V16`) được ghi nhận trung thực là `NOT RUN` / `BLOCKED` cho tới khi Owner thực nghiệm và phê duyệt.

## Danh mục tài liệu
- Đặc tả & Thiết kế: `docs/01_PRODUCT.md` → `docs/12_MVP_REFINEMENT.md`, `docs/adr/`
- Hướng dẫn người dùng cuối: `docs/QUICKSTART_VI.md`, `THIRD_PARTY_NOTICES.md`
- Quản lý & Bàn giao: `planning/BACKLOG.csv`, `planning/TRACEABILITY.csv`, `planning/ACCEPTANCE_CHECKLIST.md`, `planning/M0_HANDOFF_REPORT.md`, `planning/M5_MVP_HANDOFF_REPORT.md`
