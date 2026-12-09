# Voice Studio — Bộ đặc tả từ 0 đến MVP

**Phiên bản tài liệu:** 3.0 · 09/12/2026 · Tiếng Việt · Windows x64. Đây là gói tài liệu thiết kế cho coding agent, không chứa EXE hay source app đã triển khai. Tất cả tính năng và hiệu năng là yêu cầu/mục tiêu, chưa được chứng minh bằng chạy thử.

## Sản phẩm
Một phòng thu giọng nói thời gian thực nhỏ gọn dành cho gamer, người gọi Discord/Meet, học sinh sinh viên và người hát karaoke. Người dùng chọn mic, chọn preset, bật Live, tùy chọn monitor qua tai nghe, ghi âm hoặc đưa giọng đã xử lý vào ứng dụng khác qua thiết bị audio ảo tương thích. Không AI API, không clone giọng người thật, không dịch vụ cloud.

## Quyết định kỹ thuật
Windows EXE native .NET 10 LTS + WPF + NAudio/WASAPI; DSP managed trước, chỉ thêm thư viện C++ MIT khi benchmark cần. Web app không thể thay mic toàn hệ thống một cách độc lập, PWA không thay được virtual audio driver. Có thể có landing page tải app nhưng không phải runtime. Driver audio ảo bên thứ ba cài riêng theo hướng dẫn, không tự viết driver trong MVP. Hai gói Lite/Standalone cùng tính năng, không khóa tính năng trên máy yếu.

## Bắt đầu — Antigravity trước, reviewer sau
1. Giải nén folder riêng cho mỗi dự án. Mở Antigravity ở root, đọc `GEMINI.md` + `AGENTS.md`; chạy `python tools/validate_blueprint.py` (chỉ dùng cho phát triển). Chọn prompt A trong `prompts/START_HERE.md`; Antigravity khởi tạo M0 nếu chưa có repo, không khởi tạo lại nếu đang triển khai.
2. Khi có candidate commit, Antigravity bàn giao SHA, test/evidence, scope và report. Mở Codex/Claude Code ở worktree riêng cùng SHA; dùng prompt B/C. Không cùng chỉnh một working tree.
3. Review độc lập, báo cáo lỗi và ý tưởng theo `planning/REVIEW_REPORT_TEMPLATE.md`. Nếu cần sửa, claim fix rõ ràng, branch riêng, regression test và handoff; Antigravity điều phối tích hợp, agent khác xác minh patch.
4. Owner kiểm thử Windows thật theo docs/06, duyệt gate/merge. Dùng prompt D/E cho vòng sửa và retest. Chỉ tiếp tục milestone sau khi đạt gate. Không công bố app nếu mới kiểm tra tài liệu.

## Nội dung folder
| Tệp | Vai trò |
|---|---|
| AGENTS.md / CLAUDE.md | Quy tắc coding agent / Claude Code |
| docs/01_PRODUCT.md | Mục tiêu, tính năng P0/P1, user journeys |
| docs/02_UX.md | Giao diện, trạng thái, accessibility |
| docs/03_ARCHITECTURE.md | Module, luồng dữ liệu, driver, lỗi, thư mục source |
| docs/04_ROADMAP.md | M0→M6, gate và deliverable |
| docs/05_PERFORMANCE.md | Ngân sách, đo và tối ưu |
| docs/06_QA.md | Test case và checklist chung |
| docs/07_RELEASE.md | Setup, packaging, release |
| docs/08_CONTRACTS.md | Preset, state, DSP, routing contract |
| docs/09_REFERENCES.md | Tài liệu kỹ thuật chính thức, license |
| contracts/default-settings.json | Mẫu schema để triển khai (không phải config app đang chạy) |
| planning/ | Backlog, checklist, template benchmark, báo cáo, changelog |
| prompts/ | Prompt khởi động, task, reviewer, UI |

## Định nghĩa MVP
Tất cả P0 trong 01_PRODUCT có hoạt động thật, đóng gói được, kiểm thử các thiết bị, virtual cable đã cài, xử lý disconnect, bảo vệ âm lượng và file recording; đáp ứng gate trong 04/05/06. Không cam kết chất lượng tương đương phòng thu thương mại hay zero latency. Tối ưu theo benchmark, không đánh đổi chức năng cốt lõi. Không gọi MVP hoàn tất trước khi chủ dự án kiểm tra.

## Bản 3.0 — đọc trước khi giao task
- Antigravity viết code chính và điều phối tích hợp; Codex và Claude Code kiểm thử độc lập, đề xuất và sửa lỗi có claim. Cả ba ngang quyền chuyên môn, owner duyệt scope/merge/phát hành. Đọc `AGENTS.md`, `GEMINI.md`, `codex.md`, `CLAUDE.md`, `docs/10_AGENT_COLLABORATION.md`, `planning/AGENT_ROLES.json`. Phạm vi tính năng, công nghệ và ngân sách hiệu năng từ v2 được giữ nguyên.
- Bổ sung MVP: **Nghe thử A/B + health check đường âm thanh**. Quick Check: chủ động ghi tối đa 10 giây vào RAM (dry/wet cùng nguồn), nghe A/B tuần tự qua output người dùng chọn, không route vào cable/record mặc định; bảng health check mic/clip/route, lỗi có hướng dẫn. Không tự lưu hay tự mở mic. Thêm 1 preset user lưu nhanh từ kết quả đã chỉnh; dùng engine hiện có.
- `docs/11_QUALITY_GATES.md`: gate reproducible, hardware, package, beta; `docs/12_MVP_REFINEMENT.md`: chi tiết kỹ thuật mới. `planning/TRACEABILITY.csv` nối yêu cầu/task/test; `planning/BLUEPRINT_AUDIT.md` là kết quả rà soát tài liệu, không phải app test.
- Kiểm tra consistency: `python tools/validate_blueprint.py` (developer Python 3.10+, không phải runtime app); sau đó bắt đầu M0. Không có source code ứng dụng, benchmark hoặc EXE đã build. Các số hiệu năng là target; test Windows thật mới xác nhận. Nếu có lỗi trong lúc triển khai, tạo task fix/ADR và cập nhật đồng bộ tài liệu thay vì cố giữ thiết kế không phù hợp.
