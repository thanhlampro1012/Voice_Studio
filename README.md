# Voice Studio — Phòng thu giọng nói thời gian thực nhẹ, miễn phí, Offline cho Windows

**Phiên bản hiện tại:** `0.9.5-rc.2` (Release Candidate 2 tinh chỉnh sâu `M0 → M5`, đang ở trạng thái `IN REVIEW` chờ review độc lập & kiểm thử phần cứng vật lý) · **Nền tảng:** Windows 11 x64 · **Stack:** `.NET 10 LTS` + `WPF` + `NAudio.Wasapi 3.3.0`.

## Giá trị cốt lõi & Điểm khác biệt
Voice Studio là phòng thu giọng nói thời gian thực nhỏ gọn dành cho người gọi Discord/Google Meet, học sinh sinh viên, gamer và người hát Karaoke tại nhà:
- **100% Miễn phí & Offline (Zero Cloud / Zero Telemetry):** Không đăng nhập, không thu phí thuê bao, không gửi âm thanh hay dữ liệu cá nhân ra mạng, chạy quyền người dùng thường (`asInvoker`, non-admin).
- **Siêu nhẹ cho cả máy cấu hình thấp:** Gói `Lite ZIP` chỉ **`0.73 MiB`** (giải nén `1.90 MiB`, kèm `Launch_VoiceStudio.cmd` tự kiểm tra `.NET 10 Desktop Runtime`), gói `Standalone ZIP` (kèm sẵn runtime `.NET 10`) **`60.86 MiB`**; khởi động lạnh **`p95 = 2.04 giây`**, RAM nền **`83.2 – 86.6 MiB`**, luồng xử lý DSP thời gian thực cấp phát **`0 byte` bộ nhớ heap** trong suốt bài kiểm thử soak 60 phút.
- **Đầy đủ tính năng P0 (`F-V01` → `F-V11`) + Gói tinh chỉnh RC2:**
  - **6 Factory Presets + Lưu Preset cá nhân:** `Clean`, `Deep (-3 st)`, `Bright (+3 st)`, `Robot (Ring Mod)`, `Radio (Band-pass)`, `Karaoke` + tinh chỉnh trực tiếp Input Gain, Noise Gate, **Dynamic Vocal De-Esser** (khử chói âm gió `s/sh/ch` cho mic giá rẻ), Pitch `±12 st`, 3-Band EQ, Vocal Compressor, Echo, Reverb, **Smooth Envelope Peak Limiter (`-1 dBFS`)**, A/B Bypass mượt không click, Nhập/Xuất JSON.
  - **Nghe thử A/B 10 giây trong RAM (`Quick Check`), Nghe thử Karaoke/Soundboard khi Mic `OFF` & Kiểm tra sức khỏe (`Health Check`):** Thu đồng thời giọng Gốc (Dry) và Đã xử lý (Wet) tối đa 10 giây (`~3.66 MiB` RAM), tự tắt và nhả Mic ngay trước khi phát lại qua tai nghe; cho phép nghe thử Karaoke/Soundboard qua tai nghe ngay cả khi Mic đang `OFF`; cảnh báo tai nghe Bluetooth Hands-Free độ trễ cao và xuất báo cáo chẩn đoán đã ẩn danh mã thiết bị (`SHA-256` redacted `.txt`).
  - **Karaoke & Chỉnh cao độ đơn âm (Monophonic Pitch Correction):** Phát nhạc nền `.wav`/`.mp3` streaming tốn ít RAM, đồng bộ lời bài hát `.lrc`, dò cao độ `YIN (CMNDF)` kết hợp dịch cao độ `WSOLA` theo khóa/thang âm (`Chromatic`, `Major`, `Natural Minor`), tự động bỏ qua âm vô thanh.
  - **Soundboard bản quyền sạch & Ghi âm WAV chống mất dữ liệu:** 3 hiệu ứng tổng hợp toán học gốc (`Chime`, `Clap`, `Beep`) giới hạn đa âm an toàn; ghi âm WAV PCM 16-bit dùng tệp tạm `.wav.partial` hỗ trợ khôi phục 1-click nếu mất điện/tắt đột ngột.
  - **Định tuyến độc lập 3 đường Hot-Swap, Dò tín hiệu `CABLE Output` & UX hoàn chỉnh:** Chuyển đổi nóng `Monitor` / `Virtual Cable` / thiết bị ngay khi đang Live (tự ngắt an toàn `ROUTE_LOOP` nếu trỏ trùng thiết bị), tích hợp nút **Đo thử đầu thu `CABLE Output` (3.5s)**, hướng dẫn Onboarding 4 bước kèm nút `Test Mic Level` độc lập, phím tắt `Alt+1..5` / `Ctrl+Shift+C`, System Tray Win32 thuần (`Shell_NotifyIconW`), Global Hotkey, Song ngữ Việt/Anh 100% + Dark/Light và tương thích màn hình nhỏ `1366x768` (`125%–200%` DPI).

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
         │     Gain -> 80Hz HPF -> RMS Gate -> Dynamic High-Shelf De-Esser -> YIN F0 + WSOLA Pitch (17.6 ms)
         │     -> Robot/Radio -> 3-Band RBJ EQ -> Soft-Knee Comp -> Echo/Reverb -> Smooth -1 dBFS Limiter
         └── RouteMixMatrix (+ Streaming KaraokeBackingEngine, 3-Voice SoundboardEngine & Aux OFF Preview)
               ├──► Monitor SPSC Ring  ──► WasapiPlayer (Headphones, default OFF)
               ├──► Cable SPSC Ring    ──► WasapiPlayer (External Virtual Cable, default OFF)
               └──► Recorder SPSC Ring ──► WavFileRecorder (.wav.partial -> atomic .wav)
```

---

## Số đo kiểm chứng thực tế trên bản `0.9.5-rc.2` (Release `win-x64`)
*Môi trường đo phát triển: Windows 11 Home x64 (Build 26300), Ryzen 5 7535HS, 15.25 GiB RAM, `.NET 10.0.16` (DSP đo ở chế độ khóa `ProcessorAffinity = 4 threads` mô phỏng laptop 4 luồng; kiểm thử loopback vật lý và máy 8 GB riêng biệt xem trong `planning/M5_MVP_HANDOFF_REPORT.md`).*

| Hạng mục | Kết quả đo thực tế (`0.9.5-rc.2`) | Ngân sách mục tiêu (`docs/05`) |
|---|---|---|
| **Gói Lite ZIP** (kèm `Launch_VoiceStudio.cmd` kiểm tra Runtime) | **`0.73 MiB`** (giải nén `1.90 MiB`) | `≤ 25 MiB` |
| **Gói Standalone ZIP** (chạy ngay không cần cài gì + `sbom.spdx.json`) | **`60.86 MiB`** (giải nén `141.36 MiB`) | `≤ 100 MiB` (`≤ 200 MiB` unpacked) |
| **Khởi động lạnh (10 lần, OFF shell 5-tab)** | **`2.02 – 2.04 s` (`p95 = 2.04 s`)** | `≤ 3.0 s p95` |
| **RAM ở trạng thái OFF** | **`83.2 – 86.6 MiB`** Private (`119–123 MiB` WorkingSet kèm OS WPF/D3D DLLs) | `≤ 100 MiB` |
| **Độ trễ thuật toán Pitch `WSOLA`** | **`17.58 ms`** (`844` mẫu @ 48 kHz — thấp hơn `32.0 ms` của STFT) | Phục vụ tổng round-trip `≤ 120 ms` |
| **Tải DSP 4-luồng: Clean / Deep Pitch + De-Esser (`Balanced`)** | `p95 = 0.032 ms` / `0.065 ms` mỗi khối `5.33 ms` (**`< 0.85%` 1 luồng, `0 B` alloc**) | `≤ 12%` CPU |
| **Tải DSP 4-luồng: Karaoke F0 + Reverb (`Balanced` / `Safe`)** | `p95 = 1.15 ms` (`8.8%` 1 luồng) / **`p95 = 0.91 ms` (`4.3%` 1 luồng ở Safe), `0 B` alloc** | `≤ 20%` CPU |
| **Mô phỏng Soak 60 phút lệch xung nhịp `±0.25%`** | `172,800,000` mẫu · **`0` Underrun · `0` Overrun · `0 B` cấp phát** | Không rò rỉ, hàng đợi ổn định |

---

## Lệnh Build, Kiểm thử & Đóng gói (PowerShell 5.1+)

```powershell
# 1. Kiểm tra tính toàn vẹn của bộ đặc tả & traceability
python tools/validate_blueprint.py

# 2. Khôi phục gói theo lockfile & Build Release (TreatWarningsAsErrors=true)
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1

# 3. Chạy toàn bộ 70 bài kiểm thử tự động (Unit + DSP De-Esser/FFT/YIN/Soak + ViewModel + Integration)
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\test.ps1

# 4. Đóng gói Lite ZIP + Standalone ZIP + SPDX SBOM (0 PDB) & tạo bảng băm SHA256SUMS.txt
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\package.ps1

# 5. Chạy bộ đo Benchmark khởi động lạnh, RAM và DSP 4-thread affinity
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\benchmark.ps1
```

---

## Quy trình đa Agent & Trạng thái Gate hiện tại (v3.0)
- **Antigravity (Primary Developer):** Đã hoàn thành triển khai tuần tự các nhánh `M0` → `M5` và đợt tinh chỉnh sâu `feat/M5-rc2-deep-refinement` (`70/70` automated tests PASS, đóng gói RC `0.9.5-rc.2` kèm SPDX SBOM).
- **Codex & Claude Code (Independent Reviewers / Fixers ngang quyền):** Xem hướng dẫn tạo worktree review độc lập và danh sách commit SHA từng chặng tại `planning/M5_MVP_HANDOFF_REPORT.md` và `prompts/START_HERE.md`.
- **Owner Gate & Kiểm thử phần cứng thật:** Các bài đo độ trễ vật lý round-trip bằng thiết bị ngoài, thử nghiệm gọi Discord/Meet qua VB-CABLE đã cài, máy Windows sạch (Clean VM) và thử nghiệm 5 người dùng Beta (`M6` / `V16`) được ghi nhận trung thực là `NOT RUN` / `BLOCKED` cho tới khi Owner thực nghiệm và phê duyệt.

## Danh mục tài liệu
- Đặc tả & Thiết kế: `docs/01_PRODUCT.md` → `docs/12_MVP_REFINEMENT.md`, `docs/adr/`
- Hướng dẫn người dùng cuối: `docs/QUICKSTART_VI.md`, `THIRD_PARTY_NOTICES.md`
- Quản lý & Bàn giao: `planning/BACKLOG.csv`, `planning/TRACEABILITY.csv`, `planning/ACCEPTANCE_CHECKLIST.md`, `planning/M0_HANDOFF_REPORT.md`, `planning/M5_MVP_HANDOFF_REPORT.md`
