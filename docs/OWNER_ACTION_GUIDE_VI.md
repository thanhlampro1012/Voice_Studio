# Việc chỉ chủ dự án làm được

Bản 0.10.0-rc.1, cập nhật 23/12/2026. Mọi thứ máy kiểm được đã kiểm. Danh sách này cần tai, mic và quyết định của bạn.

## 1. Nghe bằng tai (khoảng 15 phút, nên làm trước)

Dùng mic và tai nghe có dây.

- [ ] Mở app: mic phải tắt, đèn mic của máy không sáng.
- [ ] Bấm **Thử 10 giây**, nói một câu, rồi bấm lần lượt cả chín gương mặt. Câu cũ phải được phát lại bằng giọng mới mà không mở lại mic.
- [ ] Ba giọng mới là **Sóc**, **Khổng lồ** và **Trong hang**. Nghe thử có vui tai không, có chỗ nào chói hoặc ù không.
- [ ] Bấm hết mười tiếng động. Tiếng nào dở thì ghi lại tên.
- [ ] Tab **Hát**: mở **Nhạc tập hát**, bật mic và hát. Vệt nốt phải đi theo giọng.
- [ ] Ghi âm 15 giây, nghe lại, đổi tên, rồi bấm **Đổi sang** để ra bản giọng khác.
- [ ] Có mic USB thì rút dây lúc đang bật mic. App phải tự dừng và báo bằng lời.

Muốn chỉnh giọng nào, sửa trong `src/VoiceStudio.Core/Presets/FactoryPresets.cs`.

## 2. Gọi thật qua cáp ảo

- [ ] Cài VB-CABLE từ https://vb-audio.com/Cable/.
- [ ] Tab **Gọi nhóm**: bật **Gửi giọng vào cuộc gọi**, bấm **Chọn giúp tôi**, bấm **Thử cáp**.
- [ ] Trong Discord hoặc Meet chọn mic là **CABLE Output**, rồi nhờ một người nghe thử.

## 3. Máy khác

- [ ] Chép bản standalone sang một máy Windows 11 chưa cài gì và mở lên.
- [ ] Màn hình 1366×768, hoặc phóng to 125% và 150%: không mất nút nào.
- [ ] Ngắt mạng rồi dùng thử.
- [ ] Gửi cho vài người bạn và ghi kết quả vào [BETA_TEMPLATE.csv](../planning/BETA_TEMPLATE.csv).

## 4. Phát hành

- [ ] Ưng rồi thì đánh dấu trong [ACCEPTANCE_CHECKLIST.md](../planning/ACCEPTANCE_CHECKLIST.md), nâng số phiên bản và tạo bản phát hành trên GitHub.
