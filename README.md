# Voice Studio — Phòng thu giọng nói thời gian thực nhẹ, miễn phí, Offline cho Windows

[![Windows CI](https://github.com/thanhlampro1012/Voice_Studio/actions/workflows/windows-ci.yml/badge.svg)](https://github.com/thanhlampro1012/Voice_Studio/actions/workflows/windows-ci.yml)
[![Release](https://img.shields.io/github/v/release/thanhlampro1012/Voice_Studio?include_prereleases&label=Release&color=46B9A8)](https://github.com/thanhlampro1012/Voice_Studio/releases)
[![.NET 10 LTS](https://img.shields.io/badge/.NET-10%20LTS%20WPF-512BD4)](https://dotnet.microsoft.com/)
[![License: MIT](https://img.shields.io/badge/License-MIT-46B9A8.svg)](LICENSE)
[![Offline](https://img.shields.io/badge/Privacy-100%25%20Offline%20%7C%20Zero%20Telemetry-202328)](#giá-trị-cốt-lõi--điểm-khác-biệt)

**Phiên bản hiện tại:** `0.9.8-rc.3` (Release Candidate 3 hoàn thiện toàn diện `M0 → M5`, đang ở trạng thái `IN REVIEW` chờ review độc lập & kiểm thử phần cứng vật lý) · **Nền tảng:** Windows 11 x64 · **Stack:** `.NET 10 LTS` + `WPF` + `NAudio.Wasapi 3.3.0`.

> **Tải bản chạy ngay (không cần cài Dev Tools):** Truy cập [GitHub Releases](https://github.com/thanhlampro1012/Voice_Studio/releases) để tải `VoiceStudio-0.9.8-rc.3-win-x64-standalone.zip` (`60.9 MiB`, chạy ngay trên máy Windows 11 sạch) hoặc `VoiceStudio-0.9.8-rc.3-win-x64-lite.zip` (`0.75 MiB`, dành cho máy đã có `.NET 10 Desktop Runtime`) kèm `SHA256SUMS.txt` và `sbom.spdx.json`.

## Giao diện thực tế (Windows 11 x64)

![Voice Studio — Dark Studio Mode (Tab Giọng nói & DSP Rack)](docs/images/ui_dark_voice.png)

| Giao diện Sáng (Light Studio Mode) | Karaoke, Đồng bộ LRC & Chỉnh cao độ (Singing Mode) |
|---|---|
| ![Voice Studio — Light Mode](docs/images/ui_light_voice.png) | ![Voice Studio — Karaoke & Pitch Correction](docs/images/ui_dark_karaoke.png) |

---

## Giá trị cốt lõi & Điểm khác biệt
Voice Studio là phòng thu giọng nói thời gian thực nhỏ gọn dành cho người gọi Discord/Google Meet, học sinh sinh viên, gamer và người hát Karaoke tại nhà:
- **100% Miễn phí & Offline (Zero Cloud / Zero Telemetry):** Không đăng nhập, không thu phí thuê bao, không gửi âm thanh hay dữ liệu cá nhân ra mạng, chạy quyền người dùng thường (`asInvoker`, non-admin), có sẵn script cài đặt/gỡ cài đặt per-user không cần quyền Admin.
- **Siêu nhẹ cho cả máy cấu hình thấp:** Gói `Lite ZIP` chỉ **`0.75 MiB`** (giải nén `1.95 MiB`, kèm `Launch_VoiceStudio.cmd` tự kiểm tra `.NET 10 Desktop Runtime`), gói `Standalone ZIP` (kèm sẵn runtime `.NET 10`) **`60.88 MiB`**; khởi động lạnh **`p95 = 2.03 giây`**, RAM nền **`84.3 – 97.5 MiB`**, luồng xử lý DSP thời gian thực cấp phát **`0 byte` bộ nhớ heap** trong suốt bài kiểm thử soak 60 phút.
- **Đầy đủ tính năng P0 (`F-V01` → `F-V11`) + Gói hoàn thiện RC2 & RC3:**
  - **6 Factory Presets + Lưu Preset cá nhân:** `Clean`, `Deep (-3 st)`, `Bright (+3 st)`, `Robot (Ring Mod)`, `Radio (Band-pass)`, `Karaoke` + tinh chỉnh trực tiếp Input Gain, Noise Gate, **Dynamic Vocal De-Esser**, **Auto Formant Keep (Chống giọng chuột / Anti-Chipmunk `0 ms` trễ)** & thanh trượt **Vocal Timbre (`-6..+6 dB`)**, Pitch `±12 st`, 3-Band EQ, Vocal Compressor, Echo (Mix / Delay / **Feedback**), Reverb, **Smooth Envelope Peak Limiter (`-1 dBFS`)**, A/B Bypass (`Ctrl+B`) mượt không click, Nhập/Xuất JSON.
  - **Nghe thử A/B 10 giây trong RAM (`Quick Check`) có tái tổng hợp Wet tức thì & Kiểm tra sức khỏe (`Health Check`):** Thu đồng thời giọng Gốc (Dry) và Đã xử lý (Wet) tối đa 10 giây (`~3.66 MiB` RAM), tự tắt và nhả Mic ngay trước khi phát lại qua tai nghe; **đổi Preset hoặc kéo thanh DSP lập tức cập nhật bản B (Wet) trong RAM mà không cần mở lại Mic**; cho phép nghe thử Karaoke/Soundboard qua tai nghe ngay cả khi Mic đang `OFF`; cảnh báo tai nghe Bluetooth Hands-Free và xuất báo cáo chẩn đoán ẩn danh (`SHA-256` redacted `.txt`).
  - **Karaoke & Chỉnh cao độ đơn âm (Monophonic Pitch Correction):** Phát nhạc nền `.wav`/`.mp3` streaming tốn ít RAM, tích hợp sẵn nút **🎹 Nhạc luyện thanh C Major + LRC đồng bộ (100% tổng hợp offline không lo bản quyền)** để thử ngay trong 1 cú nhấp, dò cao độ `YIN (CMNDF)` kết hợp dịch cao độ `WSOLA` theo khóa/thang âm (`Chromatic`, `Major`, `Natural Minor`), tự động bỏ qua âm vô thanh.
  - **Soundboard bản quyền sạch & Ghi âm WAV chống mất dữ liệu:** 3 hiệu ứng tổng hợp toán học gốc (`Chime`, `Clap`, `Beep`) giới hạn đa âm an toàn; ghi âm WAV PCM 16-bit dùng tệp tạm `.wav.partial` hỗ trợ khôi phục 1-click, hiển thị **dung lượng ổ đĩa trống**, trạng thái phát thử bản thu và nút **Mở vị trí tệp trong Explorer**.
  - **Định tuyến độc lập 3 đường Hot-Swap, System Tray & Dual Global Hotkey:** Chuyển đổi nóng `Monitor` / `Virtual Cable` / thiết bị ngay khi đang Live (tự ngắt an toàn `ROUTE_LOOP` nếu trỏ trùng thiết bị), nút **Đo thử đầu thu `CABLE Output` (3.5s)**, biểu tượng ứng dụng đa độ phân giải `voicestudio.ico`, System Tray Win32 đồng bộ tức thì màu Đỏ/Vàng/Xanh theo `Live`/`Record`/`Mute` (tự khôi phục nếu `explorer.exe` restart), mở lần 2 tự đánh thức cửa sổ từ Tray, **2 phím tắt toàn cục** (Bật/Dừng Live + Tắt tiếng tổng khi chơi game), phím `Ctrl+B` / `Esc` / `Alt+1..5` / `Ctrl+Shift+C`, Song ngữ Việt/Anh 100% + Dark/Light và tương thích màn hình `1366x768` (`125%–200%` DPI).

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

## Số đo kiểm chứng thực tế trên bản `0.9.8-rc.3` (Release `win-x64`)
*Môi trường đo phát triển: Windows 11 Home x64 (Build 26300), Ryzen 5 7535HS, 15.25 GiB RAM, `.NET 10.0.16` (DSP đo ở chế độ khóa `ProcessorAffinity = 4 threads` mô phỏng laptop 4 luồng; kiểm thử loopback vật lý và máy 8 GB riêng biệt xem trong `planning/M5_MVP_HANDOFF_REPORT.md`).*

| Hạng mục | Kết quả đo thực tế (`0.9.8-rc.3`) | Ngân sách mục tiêu (`docs/05`) |
|---|---|---|
| **Gói Lite ZIP** (kèm `Launch_VoiceStudio.cmd` + per-user installer) | **`0.75 MiB`** (giải nén `1.95 MiB`) | `≤ 25 MiB` |
| **Gói Standalone ZIP** (chạy ngay không cần cài gì + `sbom.spdx.json`) | **`60.88 MiB`** (giải nén `141.41 MiB`) | `≤ 100 MiB` (`≤ 200 MiB` unpacked) |
| **Khởi động lạnh (10 lần, OFF shell 5-tab + icon `.ico`)** | **`2.01 – 2.03 s` (`p95 = 2.03 s`)** | `≤ 3.0 s p95` |
| **RAM ở trạng thái OFF** | **`84.3 – 97.5 MiB`** Private (`124–140 MiB` WorkingSet kèm OS WPF/D3D DLLs) | `≤ 100 MiB` |
| **Độ trễ thuật toán Pitch `WSOLA` + Anti-Chipmunk Formant** | **`17.58 ms`** (`844` mẫu @ 48 kHz + `0.0 ms` bù Formant/Timbre) | Phục vụ tổng round-trip `≤ 120 ms` |
| **Tải DSP 4-luồng: Clean / Deep Pitch + Formant + De-Esser (`Balanced`)** | `p95 = 0.030 ms` / `0.057 ms` mỗi khối `5.33 ms` (**`< 0.80%` 1 luồng, `0 B` alloc**) | `≤ 12%` CPU |
| **Tải DSP 4-luồng: Karaoke F0 + Reverb (`Balanced` / `Safe`)** | `p95 = 1.38 ms` (`10.6%` 1 luồng) / **`p95 = 0.91 ms` (`4.87%` 1 luồng ở Safe), `0 B` alloc** | `≤ 20%` CPU |
| **Mô phỏng Soak 60 phút lệch xung nhịp `±0.25%`** | `172,800,000` mẫu · **`0` Underrun · `0` Overrun · `0 B` cấp phát** | Không rò rỉ, hàng đợi ổn định |

---

## Lệnh Build, Kiểm thử & Đóng gói (PowerShell 5.1+)

```powershell
# 1. Kiểm tra tính toàn vẹn của bộ đặc tả & traceability
python tools/validate_blueprint.py

# 2. Khôi phục gói theo lockfile & Build Release (TreatWarningsAsErrors=true)
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1

# 3. Chạy toàn bộ 77 bài kiểm thử tự động (Unit + DSP Formant/De-Esser/FFT/YIN/Soak + ViewModel + Integration)
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\test.ps1

# 4. Đóng gói Lite ZIP + Standalone ZIP + Per-User Installer + SPDX SBOM (0 PDB) & SHA256SUMS.txt
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\package.ps1

# 5. Chạy bộ đo Benchmark khởi động lạnh, RAM và DSP 4-thread affinity
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\benchmark.ps1
```

---

## Quy trình đa Agent & Trạng thái Gate hiện tại (v3.0)
- **Antigravity (Primary Developer):** Đã hoàn thành triển khai tuần tự các nhánh `M0` → `M5` cùng hai đợt hoàn thiện sâu `RC2` và `RC3` (`feat/M5-rc3-complete-studio-github`, `77/77` automated tests PASS, đóng gói `0.9.8-rc.3` kèm per-user installer & SPDX SBOM).
- **Codex & Claude Code (Independent Reviewers / Fixers ngang quyền):** Xem hướng dẫn tạo worktree review độc lập và danh sách commit SHA từng chặng tại `planning/M5_MVP_HANDOFF_REPORT.md` và `prompts/START_HERE.md`.
- **Owner Gate & Kiểm thử phần cứng thật:** Các bài đo độ trễ vật lý round-trip bằng thiết bị ngoài, thử nghiệm gọi Discord/Meet qua VB-CABLE đã cài, máy Windows sạch (Clean VM) và thử nghiệm 5 người dùng Beta (`M6` / `V16`) được ghi nhận trung thực là `NOT RUN` / `BLOCKED` cho tới khi Owner thực nghiệm và phê duyệt.

## Danh mục tài liệu
- Đặc tả & Thiết kế: `docs/01_PRODUCT.md` → `docs/12_MVP_REFINEMENT.md`, `docs/adr/`
- Hướng dẫn người dùng & chủ dự án: `docs/QUICKSTART_VI.md`, `docs/OWNER_ACTION_GUIDE_VI.md`, `THIRD_PARTY_NOTICES.md`, `LICENSE`
- Quản lý & Bàn giao: `planning/BACKLOG.csv`, `planning/TRACEABILITY.csv`, `planning/ACCEPTANCE_CHECKLIST.md`, `planning/M0_HANDOFF_REPORT.md`, `planning/M5_MVP_HANDOFF_REPORT.md`
