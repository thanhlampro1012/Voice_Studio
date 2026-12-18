# Hướng dẫn Phần việc dành cho Chủ dự án (Owner Action Guide)

**Dự án:** Voice Studio (`0.9.8-rc.3` · https://github.com/thanhlampro1012/Voice_Studio)  
**Cập nhật:** 2026-12-18

Toàn bộ công việc kỹ thuật tự động (mã nguồn `M0 → M5 + RC2/RC3`, `77/77` unit/DSP/integration tests, đóng gói Lite/Standalone + SPDX SBOM, ảnh giao diện thực tế, `LICENSE` MIT, nâng cấp GitHub Actions Node 24, đẩy lên `main`, chuyển `PUBLIC` và tạo GitHub Pre-release `v0.9.8-rc.3`) đã được hoàn tất.

Dưới đây là **đúng các việc chỉ bạn (chủ dự án) mới thực hiện được bằng phần cứng/tai nghe thật và quyền quyết định cá nhân** để nâng từ bản `0.9.8-rc.3` dùng ngay lên bản chuẩn **`v1.0.0-mvp`**:

---

## 1. Nghe thử & tinh chỉnh chất lượng âm thanh bằng tai thật (10–15 phút) — *Khuyến nghị làm đầu tiên*

Mở ứng dụng tại `artifacts\publish\lite\VoiceStudio.App.exe` (hoặc tải từ GitHub Pre-release `v0.9.8-rc.3`) với **mic + tai nghe có dây** của bạn:

- [ ] **Kiểm tra quyền riêng tư khi khởi động (`V-01`):** Xác nhận trạng thái luôn là `○ OFF — Tắt`, đèn mic chưa sáng, thanh meter ở `-∞ dBFS`.
- [ ] **Thử Nghe thử A/B (`Ctrl+Shift+C` — `V-17`):** Thu 5–10 giây giọng thật -> nghe **Bản A (Gốc)** và **Bản B (Đã xử lý)** -> đổi lần lượt qua 6 Preset (`Clean`, `Deep`, `Bright`, `Robot`, `Radio`, `Karaoke`), kéo thử **Auto Formant Keep**, **Vocal Timbre**, **De-Esser** để kiểm tra bản B cập nhật ngay trong RAM mà không mở lại Mic.
- [ ] **Thử Karaoke 1-click (`V-11`, `V-12`):** Vào tab **2. Karaoke / Hát** -> bấm **🎹 Nhạc luyện thanh C Major + LRC** -> bấm Phát -> bật **Chỉnh cao độ (Key `C`, Scale `major`)** rồi hát thử xem lời LRC chạy đồng bộ và hiển thị nốt đúng thực tế.
- [ ] **Thử Ghi âm & Phát lại (`V-10`):** Bấm **Bắt đầu Live (`Ctrl+Shift+L`)** -> bấm **Ghi âm WAV (`Ctrl+R`)** khoảng 15–30 giây -> bấm Dừng -> vào tab **4. Bản thu & Kết nối** bấm **▶ Nghe / Dừng** và **Mở tệp**.
- [ ] **Thử rút nóng Mic USB (`V-08` — nếu có mic rời):** Rút cáp USB khi đang Live -> xác nhận app tự dừng về `ERROR` an toàn, không treo và không tự phát ra loa ngoài.

> Nếu nghe thấy Preset nào hơi dày/mỏng hoặc vang hơi nhiều theo giọng thật của bạn, chỉ cần nhắn lại mức tinh chỉnh mong muốn để điều chỉnh thông số trong `src/VoiceStudio.Core/Presets/FactoryPresets.cs`.

---

## 2. Kiểm thử Virtual Mic thật với Discord / Google Meet (`V-07`, `V-18`) — *Tùy chọn nếu dùng cho Voice Chat*

Máy phát triển chưa cài driver cáp ảo bên thứ ba, nên cổng này đang ghi trung thực là `BLOCKED`:

- [ ] Tải và cài đặt **VB-CABLE** có chữ ký số từ trang chính thức: https://vb-audio.com/Cable/ (chạy bộ cài với quyền Admin một lần và khởi động lại máy nếu bộ cài yêu cầu).
- [ ] Mở lại **Voice Studio** -> tab **4. Bản thu & Kết nối** -> bấm **Làm mới** -> tích **Đưa giọng đã xử lý qua đường Virtual Mic** -> bấm **Tự chọn CABLE Input**.
- [ ] Bấm **Bắt đầu Live**, nói vào Mic và bấm **Kiểm tra thu thử CABLE Output (3.5s)** ngay trong Voice Studio để xác nhận đường truyền nội bộ có tín hiệu.
- [ ] Mở **Discord** hoặc **Google Meet** -> Cài đặt Âm thanh -> chọn Microphone là **`CABLE Output (VB-Audio Virtual Cable)`** -> bấm **Let's Check / Kiểm tra Mic** trong Discord để xác nhận đầu bên kia nghe rõ giọng đã chỉnh, không hú và không đổi Mic/Loa mặc định của Windows.

---

## 3. Kiểm thử Clean PC, Máy yếu 8 GB RAM, DPI & Offline (`SYS-01`, `SYS-04`, `SYS-07`, `V-06`) — *Trước khi gắn tag `v1.0.0-mvp`*

- [ ] **Clean Windows (`SYS-01`):** Chép `VoiceStudio-0.9.8-rc.3-win-x64-standalone.zip` sang một máy Windows 11 khác chưa cài `.NET SDK` (hoặc Windows Sandbox), giải nén vào thư mục có dấu tiếng Việt và mở chạy kiểm tra.
- [ ] **Màn hình nhỏ & Scale DPI (`SYS-04`):** Nếu test trên laptop màn hình `1366×768` hoặc Windows Display Scale `125% / 150% / 200%`, kiểm tra không bị mất nút, bấm `Tab` / `Alt+1..5` di chuyển đầy đủ.
- [ ] **Kiểm chứng 100% Offline (`SYS-07`):** Ngắt Wi-Fi/mạng hoặc mở `Resource Monitor -> Network` khi đang chạy Voice Studio để xác nhận `VoiceStudio.App.exe` có `0` kết nối mạng nền.
- [ ] **Thử Beta ngắn (`V-16` — tùy chọn):** Gửi file Standalone ZIP cho 3–5 người bạn test thử luồng cơ bản (chọn mic -> Nghe thử A/B -> lưu preset -> ghi âm trong ≤ 2 phút) và ghi nhận kết quả vào [planning/BETA_TEMPLATE.csv](../planning/BETA_TEMPLATE.csv).

---

## 4. Review Độc lập & Chốt phát hành chính thức `v1.0.0-mvp`

- [ ] *(Tùy chọn theo quy trình 3 agent trong `AGENTS.md`)* Giao **Codex** (Prompt B) hoặc **Claude Code** (Prompt C trong [prompts/START_HERE.md](../prompts/START_HERE.md)) đọc commit `main` hiện tại và lập báo cáo review độc lập.
- [ ] Khi các mục bạn cần ở trên đã đạt, đánh dấu `[x]` tương ứng trong [planning/ACCEPTANCE_CHECKLIST.md](../planning/ACCEPTANCE_CHECKLIST.md), chuyển trạng thái trong [planning/BACKLOG.csv](../planning/BACKLOG.csv) sang `DONE`, nâng phiên bản lên `1.0.0`, tạo tag `v1.0.0-mvp` và gỡ cờ `Pre-release` trên GitHub Release.

---

## 5. Nội dung mẫu sẵn sàng dán vào CV / LinkedIn Portfolio

Bạn có thể dùng trực tiếp đoạn mô tả ngắn dưới đây (toàn bộ số liệu đều đã được đo kiểm thật và công khai trên repo):

> **Voice Studio — Offline Real-Time Voice DSP, Karaoke & Audio Routing Desktop App (Windows x64)**  
> *Tech stack:* C# 14, .NET 10 LTS, WPF, WASAPI (`NAudio.Wasapi 3.3.0`), Win32 P/Invoke, GitHub Actions CI, xUnit  
> *GitHub:* https://github.com/thanhlampro1012/Voice_Studio  
> - Designed and implemented a zero-allocation real-time audio DSP pipeline (`0 B` heap allocation across 60-minute `172.8M`-sample clock-drift soak tests) featuring lock-free SPSC ring buffers, 4-point Hermite PI adaptive resampling (`±0.5%` drift control), WSOLA dual-head pitch shifting (`17.58 ms` latency), zero-latency formant/timbre tilt compensation, sidechain dynamic De-Esser, YIN monophonic F0 singing pitch correction, and `-1 dBFS` smooth peak limiting.  
> - Engineered independent 3-route WASAPI audio routing (Headphone Monitor, External Virtual Audio Cable with feedback-loop protection, and crash-safe `.wav.partial` streaming recorder), 10-second RAM-only A/B Quick Check with instant live re-synthesis, synchronized LRC Karaoke engine, and native Win32 Tray / Dual Global Hotkeys without WinForms or Electron bloat.  
> - Optimized for low-spec laptops: **`0.75 MiB` Lite ZIP** / **`60.88 MiB` Standalone ZIP**, **`p95 = 2.03 s` cold launch**, **`84–97 MiB` idle private RAM**, **`< 0.8%` single-thread DSP load**, backed by **77 automated tests**, SPDX 2.3 SBOM, and automated Windows CI.
