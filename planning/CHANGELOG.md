# Changelog

## Unreleased
- **M0 (`0.1.0-m0`, `V00` + `V01`) — 2026-12-09 (IN REVIEW):**
  - Initialized `.NET 10 LTS` (`10.0.405`) solution `VoiceStudio.sln` (`Core`, `Dsp`, `Storage`, `Audio`, `App` WPF OFF shell, `Core.Tests`, `Dsp.Tests`, `Integration.Tests`).
  - Pinned `NAudio.Wasapi 3.3.0` (MIT, pulls `NAudio.Core 3.3.0` MIT) with `packages.lock.json` (`win-x64`), `THIRD_PARTY_NOTICES.md`, `ADR-001`, PowerShell build/test/package/benchmark scripts, and GitHub Actions Windows CI.
  - Verified Release locked-mode build (0 warnings/errors), 17/17 deterministic tests, smoke packaging (`Lite ZIP 0.52 MiB`, `Standalone ZIP 60.65 MiB`), Unicode-path launch, and single-instance clean exit. Hardware/clean-PC gates remain `NOT RUN`.
- Tài liệu thiết kế MVP v1.0, 09/12/2026.
- Chưa có implementation; chưa chạy test ứng dụng.

## 2.0 — 2026-12-09 (blueprint only)
- Unified equal authority instructions, GEMINI.md + codex.md, refreshed CLAUDE.md/AGENTS.md and agent workflow.
- Added F-V11: Nghe thử A/B + health check đường âm thanh; V17/V18 and V-17/V-18; traceability, QA gates and beta template.
- Clarified hardware feasibility, size/quality budgets and packaging; added validation script and audit. No app code or runtime benchmark yet.

## 3.0 — 2026-12-09 (blueprint only)
- Antigravity primary developer; Codex and Claude Code independent reviewer/fixer, equal technical authority. Owner controls scope, integration approval and release.
- Added explicit claim-based bugfix, independent review on candidate/integrated SHA, role-specific prompts, review report and role manifest; updated roadmap, rules, release, gates, validator.
- MVP features, technology, budgets, backlog and acceptance IDs unchanged from v2. No application implementation or hardware benchmark performed.
