# 09 — Nguồn kỹ thuật và kiểm tra bản quyền

- Microsoft Low latency audio: https://learn.microsoft.com/en-us/windows-hardware/drivers/audio/low-latency-audio — shared-mode/period tùy driver, không hứa buffer giống nhau.
- NAudio project: https://github.com/naudio/NAudio ; WASAPI https://github.com/naudio/NAudio/blob/main/src/NAudio.Wasapi/README.md ; pitch prototype https://github.com/naudio/NAudio/blob/main/Docs/SmbPitchShiftingSampleProvider.md . Kiểm tra stable package và API đúng version; MIT theo upstream, xác minh transitive notices.
- Signalsmith Stretch: https://github.com/Signalsmith-Audio/signalsmith-stretch — MIT theo upstream, pitch/time và latency report; chỉ chọn nếu benchmark prototype fail và đã duyệt ADR.
- VB-CABLE vendor: https://vb-audio.com/Cable/ — virtual playback/capture endpoints, donationware; người dùng tải chính thức. Không mặc định được quyền redistribute; kiểm tra terms/usage license.
- Driver signing: https://learn.microsoft.com/en-us/windows-hardware/drivers/install/driver-signing — lý do không ship tự viết driver ở MVP.


## Nguồn chung (đã tra cứu 09/12/2026)
- Microsoft .NET lifecycle: https://learn.microsoft.com/en-us/dotnet/core/releases-and-support — chọn .NET 10 LTS; pin servicing release stable thực tế ở M0.
- .NET publish: https://learn.microsoft.com/en-us/dotnet/core/deploying/ — so sánh framework-dependent và self-contained.
- Single-file: https://learn.microsoft.com/en-us/dotnet/core/deploying/single-file/overview — single file không đồng nghĩa nhỏ hoặc nhanh; runtime/native extraction cần benchmark.
- Windows distribution: https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/choose-distribution-path — lựa chọn portable/installer và signing.
- WPF DPI: https://learn.microsoft.com/en-us/windows/desktop/hidpi/declaring-managed-apps-dpi-aware — kiểm thử per-monitor DPI.

Tài liệu là đề xuất kỹ thuật, không phải kết quả benchmark. Trước khi pin package, mở upstream release/license chính thức, ghi phiên bản/hash/giấy phép, điều kiện phân phối model/driver/assets và phụ thuộc gián tiếp. Không copy nguyên tài liệu nguồn; API có thể thay đổi theo version.

## Quy tắc agent và packaging (kiểm tra lại 09/12/2026)
- Codex, custom instructions AGENTS.md: https://developers.openai.com/codex/guides/agents-md — file codex.md không được giả định tự load.
- Claude Code: https://code.claude.com/docs/en/how-claude-code-works — CLAUDE.md, project context.
- Antigravity Rules: https://antigravity.google/docs/rules/ — AGENTS.md/GEMINI.md tại workspace root, không cần cấu hình quyền rộng.
- Microsoft WPF trimming incompatibility: https://learn.microsoft.com/en-us/dotnet/core/deploying/trimming/incompatibilities — PublishTrimmed=false, không NativeAOT WPF cho MVP; giảm asset/dependency trước.
