# ADR-000 — Quyết định ban đầu (đề xuất, chờ chủ dự án xác nhận)

Ngày: 2026-12-09. Status: PROPOSED. Không phải kết quả kiểm thử.

- Windows 11 x64 native, local-first. Tránh Electron/full web runtime, backend bắt buộc, tài khoản, cloud API, subscription.
- .NET 10 LTS WPF cho shell native; Lite dùng runtime sẵn có, Standalone kèm runtime. Không coi một EXE là tiêu chí bắt buộc; ưu tiên đơn giản cho người dùng và gói có thể đo.
- Không kernel driver tự viết trong MVP; không mở quyền admin thường trực. Không telemetry ngầm. Assets có giấy phép rõ.
- Dữ liệu local versioned, atomic writes; release qua repo riêng, beta nhỏ, user approval.
- Số liệu hiệu năng trong docs/05 là mục tiêu đề xuất; điều chỉnh bằng đo đạc và ADR, không hứa máy nào cũng đạt.

## Mẫu ADR mới
- Title / status / date / author:
- Vấn đề + constraint + milestone:
- Alternatives và evidence (size, CPU, latency, quality, license, compatibility):
- Quyết định, lý do, tác động và rollback:
- Acceptance tests / migration / owner approval:

## Quyết định riêng

- WPF + NAudio managed đầu tiên; Signalsmith C++ chỉ là fallback nếu V-03/V-06/V-12 không đạt. Không nhúng engine AI voice conversion. Ngoại lệ virtual mic: cần virtual cable bên thứ ba, cài riêng, không cần thiết cho record/monitor. Chấp nhận P0 route hoạt động khi thiết bị tương thích đã được cài, không hứa one-click driver.

## Bản 2.0 — proposed, chưa benchmark
Ba agent ngang quyền; owner duyệt. Nghe thử A/B + health check đường âm thanh bổ sung P0, dùng lại engine hiện có; nếu budget/compatibility không đạt thì spike/ADR trước khi đổi stack. Xem docs/12. Không đổi scope P1 thành P0 ngầm.

## 3.0 — phân công theo yêu cầu owner (09/12/2026)
Thay thế cách phân vai luân phiên mặc định ở v2: Antigravity primary developer, Codex và Claude Code independent reviewer/fixer. Ba agent ngang quyền về chuyên môn, owner duyệt scope/ADR/quyền/merge/phát hành. Review-only production mặc định; fix có claim, branch riêng và review khác tác giả. Không đổi kiến trúc, scope, dependency, ngân sách hiệu năng hay feature/test IDs. Tham chiếu docs/10 và planning/AGENT_ROLES.json.
