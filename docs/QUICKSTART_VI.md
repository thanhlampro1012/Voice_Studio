# Dùng Voice Studio

Bản 0.10.0-rc.1, Windows 11 64-bit.

## Mở lần đầu

1. Giải nén vào chỗ nào cũng được rồi mở `VoiceStudio.App.exe`. Bản lite thì mở `Launch_VoiceStudio.cmd`, tệp này báo cho bạn biết nếu máy còn thiếu .NET 10.
2. Dưới cùng cửa sổ có hai ô: **Mic** và **Tai nghe**. Chọn đúng thiết bị của bạn.
3. Chọn một gương mặt, bấm **Thử 10 giây**, nói một câu rồi nghe lại.
4. Thích thì bấm **Bật mic**.

Muốn có lối tắt trong Start Menu thì chạy `powershell -ExecutionPolicy Bypass -File .\install-per-user.ps1`. Không cần quyền quản trị.

## Giọng

- Kéo gương mặt lên xuống để đổi cao thấp, sang hai bên để đổi ấm hay sáng. Dùng phím mũi tên cũng được.
- Vạch nhỏ trên thanh trượt là mức gốc của giọng đó.
- Chỉnh xong mà ưng, bấm dấu ba chấm cạnh **Chỉnh giọng** để lưu thành giọng riêng. Giọng riêng có gương mặt riêng.
- **Giữ chất giọng** giúp tiếng nghe vẫn ra người khi đổi cao độ nhiều. Giọng Sóc tắt mục này để nghe nhí nhố hơn.
- **Nghe giọng mình** chỉ nên bật khi đeo tai nghe. Bật với loa ngoài thì tiếng sẽ hú.

## Hát

1. Mở tab **Hát**, bấm **Mở nhạc** hoặc kéo tệp WAV, MP3 vào. Lời LRC cùng tên trong cùng thư mục được mở theo.
2. Chọn tông và điệu của bài.
3. Bật mic rồi hát. Vệt xanh là đúng nốt, vệt vàng là hơi lệch.

Chưa có nhạc thì bấm **Nhạc tập hát** để thử.

Nhạc nền chỉ phát ra tai nghe của bạn. Muốn người nghe hoặc bản thu cũng có nhạc thì bật công tắc tương ứng bên dưới.

## Tiếng động

Bấm vào ô hoặc bấm phím số từ 1 đến 0. **Thêm tiếng của bạn** nhận tệp WAV và MP3, lấy 10 giây đầu, giữ được 12 tiếng.

## Bản thu

- **Đổi sang** cạnh mỗi bản thu tạo ra một bản mới bằng giọng đang chọn. Bản cũ còn nguyên.
- **Đổi giọng một tệp** làm việc đó với tệp bất kỳ trên máy, dài tối đa 30 phút.
- Dấu ba chấm có đổi tên, mở chỗ lưu và xóa.
- Mất điện lúc đang ghi thì lần mở sau app sẽ hỏi bạn có muốn cứu bản thu dở không.

## Gọi nhóm

1. Cài một cáp ảo, ví dụ [VB-CABLE](https://vb-audio.com/Cable/), rồi khởi động lại máy nếu bộ cài yêu cầu.
2. Mở tab **Gọi nhóm**, bật **Gửi giọng vào cuộc gọi** và bấm **Chọn giúp tôi**.
3. Trong Discord, Meet hay Zoom, chọn mic là **CABLE Output**.
4. Bấm **Bật mic**.

Đừng đổi loa và mic mặc định của Windows sang CABLE. Làm vậy thì tiếng thông báo cũng lọt vào cuộc gọi.

## Phím tắt

| Phím | Việc |
|---|---|
| Ctrl+Shift+L | Bật hoặc tắt mic |
| Ctrl+R | Ghi âm |
| Ctrl+M | Im lặng |
| Ctrl+B | Nghe giọng gốc |
| Ctrl+Shift+C | Thử 10 giây |
| Alt+1 đến Alt+6 | Chuyển tab |
| Esc | Đóng phần thử giọng |

Trong **Cài đặt** còn hai phím dùng được cả khi đang ở trong game.

## Khi có trục trặc

- **Không mở được mic**: vào Cài đặt Windows, mục Quyền riêng tư, Micrô, rồi cho phép ứng dụng máy tính dùng mic.
- **Tiếng bị khựng**: vào **Cài đặt**, đổi **Cách xử lý** sang **Chắc chắn**.
- **Tai nghe Bluetooth nghe trễ và đục**: đó là giới hạn của Bluetooth khi dùng kèm mic. Hát thì nên dùng tai nghe có dây.
- **Cần gửi lỗi cho người khác xem**: vào **Cài đặt**, bấm **Lưu báo cáo lỗi**. Báo cáo không có âm thanh hay đường dẫn cá nhân.
- **Windows cảnh báo khi mở lần đầu**: app chưa mua chữ ký số. So mã trong `SHA256SUMS.txt` trước khi chạy, và đừng tắt Windows Defender.

## Dữ liệu nằm ở đâu

- Bản thu: `Music\Voice Studio`, hoặc thư mục bạn chọn.
- Cài đặt, giọng riêng, tiếng động riêng: `%LOCALAPPDATA%\VoiceStudio`.
- Gỡ bản đã cài: chạy `uninstall-per-user.ps1`. Bản thu và giọng riêng được giữ lại, trừ khi bạn thêm `-RemoveUserData`.
