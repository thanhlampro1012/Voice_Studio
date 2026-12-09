# 05 — Performance budgets Voice Studio (target, chưa đo)

Máy baseline: Windows 11 x64, CPU 4 logical threads, RAM 8 GB, iGPU, SSD; mic 48 kHz và wired headphones. Máy 16 GB thứ hai. Không GPU rời, LLM, cloud. Số đo là tiêu chí đề xuất, không phải bảo đảm mọi thiết bị. Dùng Release build; CPU % tổng máy, cộng các process app.

| Metric | Target | Gate/đo |
|---|---|---|
| Lite ZIP (runtime đã có) | ≤25 MiB | P0 packaging; asset nhỏ, đo ZIP thật |
| Standalone ZIP | ≤100 MiB | P0 packaging; nếu runtime vượt, báo breakdown/ADR, không bỏ tính năng |
| Installed size standalone | ≤200 MiB, không tính user recordings | Target; report runtime/native breakdown |
| Cold launch OFF | ≤3 s p95 | P0, 10 launches từ closed app |
| RAM OFF / Live | ≤100 / 180 MiB working set | P0 target, 5 min + soak |
| CPU OFF / Live Balanced | ≤1% / ≤12% average | P0, voice chain no correction; CPU singing ≤20% target |
| Live wired monitor latency | p95 ≤80 ms clean/basic; pitch preset ≤120 ms | P0; physical round-trip measured, report baseline device/driver; if fails adjust buffer/DSP |
| Singing correction latency | p95 ≤160 ms, target <100 ms | P0; disclose measured delay; monitor singing may be unsuitable on slower devices |
| Virtual route end-to-end local | p95 ≤150 ms basic (receiver locally) | P0; no internet; report cable device specifics |
| Dropouts | no audible recurrent drop, underrun rate <0.1% blocks over 5 min steady state | P0; start/stop excluded separately, counters |
| Soak 60 min | no crash; working set not trending up >20 MiB after warmup; rings bounded | P0; drift and recording with disk |

## Tối ưu có cơ sở
- 48 kHz mono voice; shared WASAPI event callback, negotiate 10–20 ms device buffer starting point (actual supported), Safe 20–40 ms if necessary. Block size choose from 128/256/512 samples after test; don't spin. Reverb short bounded, no convolution IR large; pitch window/overlap benchmark, effect bypass stops compute. Safe keeps pitch/EQ/gate/reverb/correction functions but lower DSP resolution/quality and potentially higher latency; no hidden disabled presets.
- UI meter max 15–20 Hz, diagnostics 1 Hz; no perpetual visualizer; hidden UI stops rendering. Use pooled/fixed buffers, bounded rings, no per-frame allocations; recording streaming. Decode backing only as needed, 3 short assets (<1 MiB total), no model download.
- Profile ETW/PerfView/WPR and stopwatch/counters, distinguish DSP block time from device latency. If block compute p95 >50% available block time, profile heavy pitch/reverb first; adapt only at safe boundaries. Avoid excessive GC, thread priority only supported audio mechanisms after testing; do not set Realtime process priority.
- Distribution: don't ship SDK or both x86/x64, no FFmpeg/Python for P0. Runtime dependency measured separately. Optional modules after MVP lazy download with consent, hash/license, fallback; do not require GPU. External cable optional separate installer size not included app ZIP, list separately.

## Measurement protocol
Follow docs/06. On each device test OFF, clean voice, deep pitch, singing with track+record, monitor+cable dual route; 3 repeats 5 minutes, soak 60 minutes max routes. Capture actual sample rate/period/buffer, endpoint IDs redacted, counters, RMS/peak, p95 latency (≥30 clicks per mode). Save `planning/BENCHMARK_TEMPLATE.csv` copy with result. If driver/BT causes fail, mark unsupported config or documented best-effort; do not claim universal latency. Budget change needs ADR with tradeoff and owner approval.

## Budget bổ sung v2
Quick Check cap RAM tăng thêm ≤4 MiB buffer audio ở 48 kHz mono (overhead tổng tăng ≤15 MiB khi active), replay không có capture; tổng RAM active target vẫn ≤180 MiB. Đo 5 phút lặp A/B 20 lần và verify buffer cleared. Ghi driver tải ngoài, wired latency và DSP modes riêng.
Đo thêm khi chạy cùng trình duyệt/Office trên máy baseline 8 GB; 4 GB chỉ exploratory. Tất cả số là target chưa đo. Xem docs/11 cách lấy p95 và tổng download thực.
