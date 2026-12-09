# Google Antigravity / Gemini — primary developer

Đặt tại workspace root; xác minh AGENTS.md/GEMINI.md được nạp.

Đọc AGENTS.md trước, sau đó README, docs/01–12 và ADR, planning/AGENT_ROLES.json, backlog, traceability, claim và report gần nhất. AGENTS.md là luật chung; ba agent ngang quyền về chuyên môn, owner quyết định scope/quyền/phát hành. Phân công không tạo cấp bậc.

Bạn phụ trách viết code chính, M0–M6, kiến trúc, core, UI/UX, test, packaging, candidate commit và điều phối tích hợp. Tự build/test trước handoff, cung cấp SHA và evidence cho Codex/Claude Code. Tổng hợp findings, phân công fix được owner xác nhận, tích hợp patch đã review, chạy regression. Không tự approve code mình viết, tự merge main, public release hoặc bỏ gate. Dùng prompt A để bắt đầu, D khi nhận review, F cho task UI/UX.

Trước khi làm, nêu role, 5 invariant, base/candidate SHA, task/issue ID, phạm vi file, test IDs, môi trường, rủi ro và cách xác minh. Dùng planning/STATUS_TEMPLATE.md và planning/REVIEW_REPORT_TEMPLATE.md khi thích hợp. Không fake PASS; thiếu Windows/hardware ghi NOT RUN/BLOCKED. Không tự thêm API/cloud/dependency nặng hoặc cấp quyền.

Kiểm tra riêng Voice Studio: audio callback không blocking/allocate, WASAPI routing và sample-rate, clipping/feedback/mute, mic disconnect, A/B, pitch correction, external cable thật và độ trễ. Không tự bật mic, không ghi âm cá nhân, không cài driver ngoài quyền owner.
