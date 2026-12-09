# 01 — Product Requirements Document (PRD)

## Vấn đề và giá trị
Các công cụ đổi giọng có thể nặng, rườm rà hoặc cần tài khoản. Voice Studio tập trung vào preset nghe rõ, ít trễ, nhanh, offline, phù hợp laptop sinh viên. Giá trị đầu tiên: trong 60 giây chọn mic, nghe thử (tai nghe) và lưu bản thu. Giá trị lặp lại: preset cá nhân, voice chat, karaoke, soundboard, recording. Không dùng streak, ads hay dark patterns.

### Người dùng và job-to-be-done
- Gamer/Discord: chọn giọng deep/robot/radio và đưa vào voice chat; cần low latency, không tác động FPS đáng kể.
- Người hát: mở backing track hợp pháp của mình, nghe giọng có pitch correction nhẹ và echo/reverb, lưu file; cần đơn giản.
- Người tạo nội dung: preview, ghi âm, preset save/import/export, có thể tái sử dụng. Không cần login.

## Phạm vi P0 (MVP)
| ID | Tính năng | Tiêu chí hành vi |
|---|---|---|
| F-V01 | Device setup | Liệt kê capture/render endpoints, chọn mic/monitor/virtual render, test level; Start/Stop độc lập, lỗi mic có thể xử lý |
| F-V02 | Live engine | PCM float mono voice, DSP chain, gain/HPF/noise gate/EQ/compressor/limiter; mức dBFS và master mute rõ |
| F-V03 | Presets và edit | Clean, Deep, Bright, Robot, Radio, Karaoke; pitch ±12 st, EQ bass/mid/treble, echo/reverb wet amount, bypass; đổi preset an toàn, lưu user presets |
| F-V04 | Virtual mic route | Wizard external virtual cable + selector render, route wet voice vào Discord/Meet qua capture endpoint bên ngoài; không có cable thì local mode chạy đầy đủ |
| F-V05 | Monitor | Chọn tai nghe, monitor mặc định OFF, cảnh báo feedback; volume riêng, không thay Windows default |
| F-V06 | Recording | Wet voice WAV, chọn đường dẫn, timer, stop/finalize, bảo vệ partial/disk full; playback test bản ghi đã lưu |
| F-V07 | Singing / karaoke | Local WAV/MP3 nếu codec sẵn có; play/pause/seek, volume backing, nhập LRC optional; pitch correction đơn âm với key/scale/strength, không AI; route backing mặc định chỉ monitor, có opt-in mix |
| F-V08 | Soundboard | 3 hiệu ứng ngắn tự tạo/được phép (chime, clap tổng hợp, beep); play/stop, volume, route opt-in; giới hạn polyphony |
| F-V09 | Cài đặt và tray | Hotkey tổng Start/Stop tùy chọn nếu không trùng; tray live/record/mute; UI EN/VI cơ bản bằng resource file nếu thời gian, VI bắt buộc; settings persist; exit thực sự stop |
| F-V10 | Lite + quality | Chọn Safe/Balanced (buffer/FX quality) mà không ẩn P0; đo latency, CPU và hiển thị lỗi, không ép GPU hoặc LLM |
| F-V11 | Nghe thử A/B + health check đường âm thanh | Quick Check: chủ động ghi tối đa 10 giây vào RAM (dry/wet cùng nguồn), nghe A/B tuần tự qua output người dùng chọn, không route vào cable/record mặc định; bảng health check mic/clip/route, lỗi có hướng dẫn. Không tự lưu hay tự mở mic. Thêm 1 preset user lưu nhanh từ kết quả đã chỉnh; dùng engine hiện có. |

## P1 sau MVP (không bắt buộc trong gói nhẹ)
Independent formant/preserve timbre chất lượng cao; RNNoise/denoise model tùy chọn và chỉ tải nếu người dùng muốn; vst plugin host (sandbox/licensing); preset marketplace; audio mixer nâng cao, dry+wet multitrack, MP3 export khi codec/licensing rõ; hotkeys soundboard tùy chọn; native virtual driver chỉ nếu có chuyên môn, kinh phí signing và test bảo mật. Không voice cloning, giả mạo người thật hoặc lách chính sách game. Không streaming/cloud karaoke catalog, không tách stem AI; không tích hợp nhạc không được cấp quyền. Auto pitch correction P0 là hiệu ứng pitch cơ bản, không phải sản phẩm Antares Auto-Tune.

## Luồng chính
1. First launch → wizard chọn mic, xem level khi chủ động test → chọn headphones nếu monitor → Start → preset → record thử → Stop. Có Skip và hướng dẫn sửa lỗi permission. Không bắt driver/network.
2. External route: vào Connections → kiểm tra virtual device cài sẵn/đọc hướng dẫn tải → chọn render endpoint CABLE Input → chọn CABLE Output làm microphone trong Discord/Meet → verify test meter/giọng trong app thứ hai → Start. Không tự đổi default device. Audio routing explicit.
3. Singing: import file → chọn key/scale → chọn correction strength và nghe → monitor volume → record wet voice → stop → lưu file. Chỉ opt-in nếu muốn trộn backing vào recording/cable; không claim hát đúng nốt hoàn hảo.
4. Rút mic trong live → mute/stop route, release thiết bị, báo lỗi → chọn mic khác → user Start. Không tự phát loa hoặc bật mic sau resume.

## Định nghĩa thành công
- 4/5 beta users hoàn thành local flow trong 2 phút không cần hướng dẫn riêng; ít nhất 2 loại mic và 1 virtual cable hoạt động thực tế trên Windows test.
- Người dùng có lý do quay lại: preset saved, karaoke/voice chat sử dụng lặp lại. Thử beta 7 ngày với 5–10 người, hỏi phiên sử dụng thật, lỗi và tính năng dùng nhiều; không analytics mặc định. Không đặt retention giả.
- Không còn P0 fail, không phát âm lớn bất ngờ, không ghi trái ý, không dữ liệu ra mạng, performance budgets đạt/ADR approved.

## Phạm vi v2
Chi tiết tại `docs/12_MVP_REFINEMENT.md`; feature mới bắt buộc cho full MVP, không phải P1. Không bổ sung runtime/server/API trả phí; các tính năng nâng cao vẫn P1.
