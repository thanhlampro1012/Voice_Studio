# Voice Studio

Đổi giọng nói ngay lúc bạn đang nói, hát karaoke, và biến một đoạn ghi âm có sẵn thành giọng khác. Chạy trên Windows 11, miễn phí, không cần mạng, không cần tài khoản.

![Màn hình chính với giọng Sóc](docs/images/ui_dark_voice.png)

## Chơi được gì

**Chín gương mặt, chín giọng.** Trầm, Trong, Rô-bốt, Bộ đàm, Karaoke, Sóc, Khổng lồ, Trong hang và giọng thật của bạn. Miệng mở theo tiếng bạn nói. Kéo gương mặt lên thì giọng cao lên, kéo xuống thì trầm đi.

**Thử 10 giây.** Nói một câu, nghe lại câu đó bằng giọng mới. Đổi sang giọng khác thì câu cũ được phát lại luôn, khỏi phải nói lại. Câu thử chỉ nằm trong bộ nhớ và mất khi bạn bấm Xong.

**Đổi giọng cả một tệp.** Chọn một tệp WAV hay MP3 (dài tối đa 30 phút), app tạo ra bản mới và giữ nguyên bản gốc.

**Hát.** Mở nhạc nền và lời LRC, vừa hát vừa thấy vệt nốt của mình so với tông bài, cuối bài biết mình đúng nốt bao nhiêu phần trăm.

**Mười tiếng động có sẵn**, bấm phím số để phát. Bạn thêm được tối đa 12 tiếng của riêng mình.

**Dùng trong cuộc gọi.** Discord, Meet, Zoom nghe được giọng đã đổi qua một cáp ảo như [VB-CABLE](https://vb-audio.com/Cable/). Cáp này là phần mềm riêng, bạn tự cài nếu cần.

| Hát theo nhạc | Bản thu |
|---|---|
| ![Tab Hát](docs/images/ui_dark_karaoke.png) | ![Tab Bản thu](docs/images/ban-thu.png) |
| **Tiếng động** | **Nền sáng** |
| ![Tab Tiếng động](docs/images/tieng-dong.png) | ![Tab Giọng trên nền sáng](docs/images/ui_light_voice.png) |

## Tải về

Vào [trang phát hành](https://github.com/thanhlampro1012/Voice_Studio/releases) và chọn một trong hai:

- **standalone**: nặng hơn, giải nén rồi mở là chạy.
- **lite**: rất nhẹ, máy phải có sẵn .NET 10 Desktop Runtime.

App chưa có chữ ký số nên Windows có thể hỏi lại ở lần mở đầu. Tệp `SHA256SUMS.txt` đi kèm để bạn kiểm tra gói tải về.

Cách dùng từng phần nằm trong [hướng dẫn nhanh](docs/QUICKSTART_VI.md).

## Mic và quyền riêng tư

- Mic chỉ mở khi bạn bấm **Bật mic**, **Ghi âm** hoặc **Thử 10 giây**. Vừa mở app thì mic luôn tắt.
- App không kết nối mạng và không gửi gì đi đâu.
- Bản thu nằm trong thư mục `Music\Voice Studio` trên máy bạn. Cài đặt nằm ở `%LOCALAPPDATA%\VoiceStudio`.

## Chưa kiểm tra được

Các phần dưới đây mới chạy qua kiểm thử tự động, chưa ai xác nhận trên thiết bị thật:

- độ trễ khi nghe qua tai nghe, và chất giọng nghe bằng tai
- cuộc gọi Discord hoặc Meet thật qua VB-CABLE
- máy Windows mới tinh, và máy yếu 8 GB RAM

Danh sách việc cần thử nằm trong [OWNER_ACTION_GUIDE_VI.md](docs/OWNER_ACTION_GUIDE_VI.md).

## Dành cho người viết code

.NET 10, WPF, NAudio.Wasapi 3.3.0. Cần .NET 10 SDK và Python 3.11 trở lên.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1      # dựng
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\test.ps1       # kiểm tra tài liệu và chạy test
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\package.ps1    # đóng gói hai bản zip
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\benchmark.ps1  # đo khởi động, RAM, CPU
```

| Thư mục | Bên trong |
|---|---|
| `src/VoiceStudio.App` | Giao diện, gương mặt, khay hệ thống, phím tắt |
| `src/VoiceStudio.Audio` | Mic, tai nghe, cáp ảo, ghi âm, đổi giọng tệp |
| `src/VoiceStudio.Dsp` | Đổi cao độ, dò nốt, lọc ồn, vang, chặn đỉnh |
| `src/VoiceStudio.Core` | Giọng có sẵn, tiếng động, luật định tuyến |
| `src/VoiceStudio.Storage` | Cài đặt, giọng đã lưu, danh sách bản thu |

Tiếng đi theo đường này: mic, lọc ồn, đổi cao độ, tô màu giọng, vang, chặn đỉnh, rồi tách ra tai nghe, cáp ảo và tệp ghi âm. Ba đường ra bật tắt riêng. App từ chối chạy nếu tai nghe và cáp ảo trỏ vào cùng một thiết bị, vì như vậy tiếng sẽ hú.

Thiết kế chi tiết ở `docs/`, kế hoạch và nhật ký ở `planning/`.

## Giấy phép

MIT. Phông chữ Paytone One và K2D theo SIL Open Font License. Chi tiết ở [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
