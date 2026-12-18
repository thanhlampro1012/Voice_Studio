# Báo cáo bàn giao Milestone M0 (`V00` + `V01`)

- **Task ID / branch / base commit:** `V00`, `V01` (Milestone M0) / `feat/V00-V01-m0-foundation` / base SHA `6b167639b7a73475f474b4fef863e6b4fac1aa57` (`main`)
- **Phạm vi và tài liệu đã đọc:** `AGENTS.md`, `GEMINI.md`, `README.md`, `docs/01`–`docs/12`, `docs/adr/000_INITIAL_DECISIONS.md`, `contracts/default-settings.json`, `planning/*`, `prompts/START_HERE.md`.
- **Acceptance IDs (phạm vi M0):** `SYS-01` (slice: smoke packaging + runtime config), `SYS-02` (slice: single-instance mutex + clean exit), `SYS-08` (slice: Unicode/spaced path launch + 0 PDBs + SHA-256 + `THIRD_PARTY_NOTICES.md`). Full clean-PC/upgrade/hardware tests vẫn `NOT RUN` đến M5.
- **Thiết kế & quyết định/ADR:**
  - `docs/adr/001_M0_STACK_AND_DEPENDENCIES.md` (PROPOSED): pin `.NET SDK 10.0.405` + `NAudio.Wasapi 3.3.0` trực tiếp (MIT, kéo `NAudio.Core 3.3.0` MIT), WPF thuần không thêm UI framework/WinForms, ghi nhận API WASAPI hiện đại của NAudio 3.3.0 (`WasapiRecorderBuilder`/`WasapiPlayerBuilder`), kế hoạch so sánh `SmbPitchShiftingSampleProvider` với TD-PSOLA/WSOLA tại M1 (`V17`).
- **Files thay đổi:**
  - Root & CI: `global.json`, `Directory.Build.props`, `VoiceStudio.sln`, `THIRD_PARTY_NOTICES.md`, `.github/workflows/windows-ci.yml`, `docs/adr/001_M0_STACK_AND_DEPENDENCIES.md`
  - Source: `src/VoiceStudio.Core/*`, `src/VoiceStudio.Dsp/*`, `src/VoiceStudio.Storage/*`, `src/VoiceStudio.Audio/*`, `src/VoiceStudio.App/*` + `packages.lock.json`
  - Tests & Scripts: `tests/VoiceStudio.Core.Tests/*`, `tests/VoiceStudio.Dsp.Tests/*`, `tests/VoiceStudio.Integration.Tests/*`, `scripts/build.ps1`, `scripts/test.ps1`, `scripts/package.ps1`, `scripts/benchmark.ps1`
  - Tracking: `planning/BACKLOG.csv`, `planning/CHANGELOG.md`, `planning/M0_HANDOFF_REPORT.md`
- **Commands đã chạy & kết quả thật:**
  - `python tools/validate_blueprint.py` → Exit `0` (PASS static blueprint checks & v3 role manifest)
  - `powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1` → Exit `0` (`dotnet restore --locked-mode` + `dotnet build -c Release --no-restore`: `0 Warning(s)`, `0 Error(s)`)
  - `powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\test.ps1` → Exit `0` (`17/17` passed: Core `11/11`, Dsp `3/3`, Integration `3/3`)
  - `powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\package.ps1` → Exit `0`:
    - `Lite ZIP`: `0.52 MiB` (budget `<= 25 MiB`), unpacked `1.45 MiB`, SHA-256 `09a254685685650c88feb131862408139e7e8df300e2c18c89894d725d47ae16`
    - `Standalone ZIP`: `60.65 MiB` (budget `<= 100 MiB`), unpacked `140.91 MiB` (budget `<= 200 MiB`), SHA-256 `18ef0372b53630cc3e335377168e2051d92ea3871a8290218c75466b05726b7a`
    - Đã xác minh 0 file `.pdb` trong cả 2 thư mục publish và có `THIRD_PARTY_NOTICES.md`.
  - `powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\benchmark.ps1` → Exit `0`:
    - M0 DSP stub `256-sample @ 48kHz` (1000 runs): `p50=0.00280 ms`, `p95=0.00410 ms`, `max=0.01090 ms`
    - Lite OFF-shell smoke launch (`--smoke-exit`): Run 1 `14869.13 ms` (first-run OS scan), Run 2 `1023.22 ms`, Run 3 `1020.74 ms` (`artifacts/qa/benchmark_m0_smoke.csv`).
  - Unicode/spaced path launch (`artifacts/qa/test thử nghiệm/lite/VoiceStudio.App.exe --smoke-exit`) → Exit `0`
  - Single-instance + `CloseMainWindow` test (`VoiceStudio.App.exe`) → Second instance Exit `0`, primary exited cleanly (`HasExited=True`, Exit `0`).
- **Unit/integration test:** `PASS` (`17/17` deterministic tests; no audio device activated).
- **Windows/manual/hardware:**
  - M0 app shell smoke tests (launch/exit/single-instance/Unicode path) trên Windows 11 Home x64 Build `26300`, Ryzen 5 7535HS (`6C/12T`), `15.25 GiB` RAM: `PASS` (scope M0 OFF shell).
  - Clean Windows VM offline test, máy baseline 8 GB (`4T`), và mọi test phần cứng âm thanh (`V-01..V-18`): `NOT RUN` (đúng phạm vi M0).
- **Benchmark trước/sau, cấu hình và phương pháp:** Ghi nhận smoke floor trong `artifacts/qa/benchmark_m0_smoke.csv` và `artifacts/qa/environment.txt` (gitignored); chưa có số đo runtime audio/CPU soak.
- **Bảo mật/quyền riêng tư/license review:**
  - App chạy `asInvoker` (non-admin), không kích hoạt mic/render khi khởi động, không network request, không telemetry.
  - Dependency runtime chỉ gồm `NAudio.Wasapi 3.3.0` (MIT) và `NAudio.Core 3.3.0` (MIT).
- **Vấn đề còn tồn tại, cách tái hiện, bước rollback:**
  - `ExecutionPolicy` mặc định trên một số máy Windows chặn chạy trực tiếp `.\scripts\*.ps1`; khắc phục bằng `powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\...`.
  - Chưa cài `.NET` / VB-CABLE trên máy dev hiện tại (chỉ ảnh hưởng từ M1 `V17` trở đi).
  - Rollback: `git checkout main` (branch `feat/V00-V01-m0-foundation` tách biệt hoàn toàn).
- **Checklist đã cập nhật:** `planning/BACKLOG.csv` (`V00`, `V01` -> `IN REVIEW`), `planning/CHANGELOG.md`. `planning/ACCEPTANCE_CHECKLIST.md` giữ nguyên `[ ]` vì các gate đầy đủ cần review độc lập và kiểm thử M5/hardware.
- **Đề xuất task tiếp theo (sau khi Owner chốt Gate M0):** Chuyển sang M1 (`V02`, `V03`, `V04`, `V17`).
- **Người duyệt / trạng thái:** Chờ review độc lập từ **Codex** / **Claude Code** và quyết định chốt Gate M0 của **Owner**.

---

## Thông tin bàn giao quy trình v3
- **Agent thực hiện / role hiện tại / reviewer độc lập:** `Antigravity` (Primary Developer) / chờ `Codex` hoặc `Claude Code` review độc lập trên worktree riêng.
- **Base commit / worktree / claim:** Base `6b167639b7a73475f474b4fef863e6b4fac1aa57` / `d:\GITHUB\Voice_Studio` / branch `feat/V00-V01-m0-foundation`.
- **Candidate SHA:** Xem commit `HEAD` mới nhất trên branch `feat/V00-V01-m0-foundation` (được ghi trong thông báo bàn giao kèm theo).
- **Lệnh review độc lập cho Codex / Claude Code (tại worktree riêng):**
  ```powershell
  git worktree add --detach ../Voice_Studio-review <candidate-sha>
  cd ../Voice_Studio-review
  python tools/validate_blueprint.py
  powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\build.ps1
  powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\test.ps1
  powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\package.ps1
  ```
