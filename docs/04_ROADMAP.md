# 04 — Roadmap 0 → MVP Voice Studio

Ước lượng công sức sinh viên + agent: khoảng 6–12 tuần part-time tùy thiết bị và quality; không deadline cứng. Làm theo gate, không song song core cùng file. M0–M2 phải chạy trên Windows thật; ưu tiên chứng minh phần khó trước khi làm giao diện hoàn chỉnh. Task cụ thể và phụ thuộc: planning/BACKLOG.csv.

| Chặng | Kết quả bàn giao | Gate |
|---|---|---|
| M0 — 0→repo | Solution, skeleton WPF có trạng thái OFF, 1 unit test, logging, fake adapters, CI, stable package/license review, benchmark harness stub | build/test Release trên Windows, app launch non-admin, no hardware activation; docs/07 commands chạy thật |
| M1 — Audio spike | Console/test harness capture mic → meter → shared WASAPI monitor có headphone warning; enumerate formats, ring buffers, stop/disconnect, latency baseline | V-01,02,06 (baseline),08,09,15 pass phần scope; số đo round-trip, CPU/RAM; nếu fail, chỉnh audio design trước UI |
| M2 — DSP | Synthetic fixtures; gain/gate/EQ/compressor/limiter/pitch/robot/radio/echo/reverb; preset save/load; singing F0/pitch correction thử nghiệm, master mute | V-03,04,05,12,14 pass; latency pitch/voice đo riêng; nếu không đạt benchmark, ADR native fallback; không gọi MVP nếu pitch correction chỉ là slider giả |
| M3 — Routes + recording | Independent rings, monitor, virtual cable wizard, Discord/Meet check, soundboard, WAV writer recovery | V-07,08,09,10,13,15 pass; không driver tự viết, không route tự động sai |
| M4 — Karaoke + UI | Local WAV/MP3, LRC, seek/pause, mix opt-in, settings/tray, final WPF design accessible, onboarding | V-11,12 và SYS-02,04,10 pass; full journey trên máy thật |
| M5 — Hardening | Device unplug/sleep/lock, corruption, load soak, clean PC package, audit dependency/license, optimizations | Tất cả P0 QA, SYS-01..10, performance docs/05; không P0/P1 severity release blocker |
| M6 — Beta/release | 5+ beta, feedback, bugfix regression, Lite/Standalone ZIP, hashes/changelog/guide | V-16 + checklist; chủ dự án duyệt version, known limits rõ; beta NOT RUN thì release chỉ alpha/internal |

## Sprint execution
M1/M2 là spike kỹ thuật: dùng UI đơn giản thật, không ưu tiên animation. M3 test trên máy có cable thật; nếu không có quyền cài driver, vẫn bàn giao monitor/record nhưng V-07 BLOCKED và chưa gọi full MVP. M4 chỉ thêm UI + kết nối logic đã test. M5 có ít nhất một vòng benchmark trước/sau; giảm buffer/quality theo số đo, không xóa P0. M6 có regression gate; nếu beta gặp lỗi, quay lại milestone liên quan.

## Definition of done từng milestone
PR có task ID, unit/contract tests, behavior manual nếu phần cứng, docs/update config, license, số đo nếu liên quan; review ít nhất một lần; không fake PASS. Commit theo `feat: ...`, `fix: ...`, ghi NOT RUN nếu môi trường agent không có mic/Windows; người dùng chạy test bằng docs/06. Dừng nếu phát sinh driver không ký, latency quá cao hoặc clipping/feedback risk.

## Gate bổ sung v2 (bắt buộc)
M1 bổ sung V17 kiểm tra virtual cable/receiver và pitch feasibility trước M2 (V-18); M4 V18 Quick Check A/B + health check (V-17) sau UI cơ sở; M5 regression toàn bộ V-01..V-15 + V-17/V-18; M6 V-16 beta. Xem backlog và docs/11; M5 bắt buộc pass mọi test P0 trừ beta, M6 test beta riêng. Không lấy task spike làm PASS tổng.

## Quy trình review v3 áp dụng cho M0–M6
Antigravity triển khai chính, tạo candidate SHA và handoff ở từng milestone; Codex/Claude Code kiểm thử độc lập, phản biện và đề xuất cải tiến, sửa lỗi trên branch riêng khi có claim xác nhận. Ít nhất một reviewer khác tác giả ở mỗi milestone, ưu tiên cả hai tại M1/M5/M6. Review lại commit tích hợp sau fix; owner chốt gate, không nhảy bước hoặc nới acceptance để đạt PASS. Xem docs/10 và prompts/START_HERE.md. Không thay đổi task IDs hay phạm vi MVP v2.
