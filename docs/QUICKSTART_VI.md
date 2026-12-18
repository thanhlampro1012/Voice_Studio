# Hướng dẫn sử dụng nhanh Voice Studio (Quickstart & Xử lý sự cố)

**Phiên bản:** `0.9.0-rc.1` · **Nền tảng:** Windows 11 x64 · **100% Offline & Miễn phí (Zero Telemetry)**

---

## 1. Bắt đầu trong 60 giây (Không cần tài khoản, không cần cài driver)
1. Giải nén thư mục Voice Studio vào vị trí bất kỳ (hỗ trợ cả đường dẫn tiếng Việt có dấu) và mở `VoiceStudio.App.exe`.
2. **Quyền riêng tư mặc định:** Khi vừa mở, Microphone, Nghe thử (Monitor) và Ghi âm đều **TẮT (`OFF`)**.
3. Ở thanh trên cùng, chọn **Mic đầu vào** của bạn.
4. Đeo tai nghe có dây, bấm **Nghe thử A/B (10s)**:
   - Ứng dụng đếm ngược 3 giây, thu tối đa 10 giây vào RAM rồi **tự tắt Mic ngay lập tức**.
   - Bấm **Nghe bản A (Gốc)** và **Nghe bản B (Đã xử lý)** để so sánh chất giọng, chỉnh Preset (`Clean`, `Deep`, `Bright`, `Robot`, `Radio`, `Karaoke`) rồi bấm **Lưu nhanh thành Preset**.
5. Khi đã ưng ý, bấm **Bắt đầu Live** (và bấm **Ghi âm WAV** nếu muốn lưu tệp âm thanh).

---

## 2. Đưa giọng đã chỉnh vào Discord / Google Meet / Zoom (Tùy chọn)
Voice Studio không tự cài kernel driver để bảo đảm an toàn hệ thống. Nếu muốn dùng giọng đã xử lý làm Microphone trong ứng dụng khác:
1. Tải và cài đặt một Virtual Audio Cable có chữ ký số từ nhà cung cấp chính thức (ví dụ **VB-CABLE** tại https://vb-audio.com/Cable/), khởi động lại máy nếu bộ cài yêu cầu.
2. Trong Voice Studio -> tab **Bản thu & Kết nối**:
   - Tích bật **Đưa giọng đã xử lý qua đường Virtual Mic**.
   - Bấm **Tự chọn CABLE Input** (hoặc chọn `CABLE Input (VB-Audio Virtual Cable)`).
3. Mở **Discord / Google Meet** -> Cài đặt Âm thanh -> chọn **Microphone đầu vào** là `CABLE Output (VB-Audio Virtual Cable)`.
4. **Quan trọng:** Không đổi Loa/Mic mặc định của Windows sang CABLE để tránh tiếng thông báo hệ thống bị vọng vào cuộc gọi.

---

## 3. Hát Karaoke & Chỉnh cao độ (Singing Mode)
1. Vào tab **Karaoke / Hát**, chọn hoặc kéo-thả tệp nhạc nền `.wav` hoặc `.mp3` trên máy của bạn. Nếu có tệp lời `.lrc` cùng tên trong cùng thư mục, lời bài hát sẽ tự động nạp!
2. Chọn **Khóa nhạc (Key)** và **Thang âm (Major / Minor / Chromatic)** rồi tích **Bật Chỉnh cao độ đơn âm (Pitch Correction)**.
3. Mặc định nhạc nền chỉ phát ra tai nghe Monitor của bạn; nếu muốn người nghe bên Discord hoặc tệp Ghi âm WAV nghe cả nhạc nền, hãy tích ô tùy chọn tương ứng ở dưới thanh âm lượng nhạc nền.

---

## 4. Xử lý sự cố thường gặp & Bảo toàn dữ liệu
- **Lỗi chặn quyền Microphone (`MIC_DENIED`):** Mở `Windows Settings -> Privacy & Security -> Microphone` và bật quyền truy cập Microphone cho ứng dụng desktop.
- **Tiếng hú / Vọng âm (Feedback):** Chỉ bật **Nghe thử (Monitor)** khi đeo tai nghe, không bật Monitor ra loa ngoài.
- **Máy cấu hình thấp / Chạy cùng game nặng:** Vào tab **Cài đặt** -> đổi **Chế độ Hiệu năng / Buffer** sang `safe` (tăng kích thước khối DSP lên 512 mẫu và giảm tải Reverb giúp CPU rất nhẹ mà vẫn giữ đủ mọi tính năng).
- **Mất điện / Tắt đột ngột khi đang ghi âm:** Mở lại Voice Studio -> vào tab **Bản thu & Kết nối**, ứng dụng sẽ tự phát hiện tệp `.wav.partial` và cho phép bạn bấm **Khôi phục WAV** chỉ với 1 cú nhấp.
- **Cảnh báo Windows SmartScreen:** Bản phát hành mã nguồn mở chưa mua chứng thư ký số thương mại (EV Code Signing) có thể hiện thông báo SmartScreen lần đầu; hãy kiểm tra đúng mã băm `SHA-256` trong `SHA256SUMS.txt` trước khi chạy, tuyệt đối không tắt Windows Defender.

---

## 5. Lưu trữ, Sao lưu, Hạ cấp & Gỡ bỏ sạch
- **Vị trí cấu hình & Preset:** `%LOCALAPPDATA%\VoiceStudio\` (`settings.json`, `presets\*.json`, `recordings-index.json`, `logs\` giới hạn ≤ 5 MiB, không bao giờ ghi nội dung âm thanh vào log).
- **Vị trí bản thu WAV mặc định:** `Music\Voice Studio\` (hoặc thư mục do bạn chọn).
- **Gỡ cài đặt (Portable):** Tắt hẳn Voice Studio (nếu đã bật *Khởi động cùng Windows* trong Cài đặt, hãy bỏ tích trước khi xóa), sau đó xóa thư mục giải nén ứng dụng. Các bản thu WAV và Preset cá nhân trong `%LOCALAPPDATA%\VoiceStudio` được giữ an toàn cho tới khi bạn chủ động xóa.
