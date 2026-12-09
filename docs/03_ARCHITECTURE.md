# 03 — Architecture Voice Studio

## Chọn nền tảng
Native WPF trên .NET 10 LTS. So sánh: web audio đủ demo trong tab nhưng không tạo Windows mic cho Discord; Electron tăng runtime RAM/size; C++/JUCE tốt DSP nhưng phức tạp và licensing cần review; WPF + NAudio phù hợp sinh viên/agent, tách DSP native nếu thật sự cần. Chỉ Windows x64 P0; mobile/web không phải bản parity. Không backend/database cloud. Settings/presets JSON nhỏ, recordings file trên máy.

## Sơ đồ và ownership
```
WPF/MVVM + tray  ── immutable config snapshot ──► AudioSessionController
capture callback ─► bounded capture ring ─► DSP worker (one owner)
  format convert/resample -> input gain -> HPF/gate -> pitch/correction
  -> EQ -> compressor -> echo/reverb -> voice limiter
  -> route mixer (soundboard/backing according to flags) -> per-route limiter
  -> bounded output rings [monitor] [virtual cable] [record]
render callbacks read rings; recording writer background thread; UI polls meter snapshots
Device notifications -> controller serialized commands; Stop cancels and joins workers
```
- Never use one queue for independent consumers. Ring capacity 100–250 ms max per route, start prefill based on measured buffer. Keep audio thread bounded; no unbounded buffering or Thread.Sleep in callback. Use float32, mono voice canonical at 48 kHz unless negotiate 44.1 for device/quality; resample once on each boundary, stereo mix only where backing/output required. Enumerate actual `WaveFormat`; handle extensible PCM/float; channel mapping explicit, avoid assuming 16-bit. Independent clocks cause drift: monitor queue fill, adaptive resample tiny correction within ±0.5% (design target), bounded overflow/drop oldest with short ramp, underflow zero + counters. Reopen cleanly on format change. No sample-rate conversion by simply re-labeling.
- `AudioSessionController`: serialized state machine OFF→Starting→Live→Stopping→OFF/Error. Cancellation token/generation; if device lost or error, stop all routes and finalize partial recording; prevent late callback using disposed buffer. Separate status master mute and recording flags; no silent auto-restart. On Stop set mute, stop producer, stop consumers, finalize file, unregister events, dispose native handles. Idempotent Stop even if partial start.
- DSP: individual state per session/channel; no shared mutable singleton, preallocate buffers, atomic snapshot at block boundary, ramp gain/filter changes, wet/dry aligned or ramp switch if latency mismatch. Peak/RMS diagnostics decimated. Compressor and limiter not safety substitute for headphone warning. Peak clamp and sanitize nonfinite; sample ceiling not true-peak guarantee. Never apply correction to backing or soundboard.
- Device selection: MMDeviceEnumerator or supported stable NAudio API; persist endpoint ID and friendly name only for display; validate actual flow; external cable is **render** endpoint, receiver sees corresponding **capture**. Require user choose; prevent route back into selected mic/cable and duplicate render endpoint for monitor/cable. Warn feedback with speakers, monitor off by default. Use WASAPI shared-mode event-driven with negotiated buffers (exclusive off). NAudio release may expose legacy vs modern classes; spike verify supported stable API, don't blindly code from main branch.
- Pitch: prototype managed `SmbPitchShiftingSampleProvider` or isolated IPitchProcessor; test quality/latency. Karaoke F0 via autocorrelation/YIN-like monophonic estimator (window 20–50 ms depending F0, hop 10–20 ms), RMS/confidence gate; target nearest MIDI note allowed scale; correction ratio bounded with smoothing; bypass unvoiced; actual pitch shifter separate. If managed latency/quality misses gate, benchmark Signalsmith Stretch behind same interface, pin MIT dependency, C ABI wrapper x64; not neural cloning. Report algorithmic delay and actual end-to-end. Robot via ring modulation or simple DSP; Radio via band-pass/EQ/compression; Deep/Bright via pitch & EQ, not independent formant.
- Backing decoder: local WAV/MP3 supported by stable decoder/Windows Media Foundation, validate format and length, file streaming; no large decode to RAM; LRC parsed text limited size, relative path safe; seek flush only backing ring. Mixer voice master plus backing/soundboard routing; master mute kills all routes. Recording default wet voice post-master, optional backing/soundboard mix route explicitly. WAV PCM16 conversion with clipping guard, writer separate bounded queue. .partial until finalized, handle classic WAV size limit by stop before 2 GB (or tested RF64 later).

## Target source tree (agent creates in M0)
```
VoiceStudio.sln
src/VoiceStudio.App/          WPF shell/views/viewmodels/tray
src/VoiceStudio.Core/         settings, preset, session state, interfaces
src/VoiceStudio.Audio/        capture/render/NAudio adapters, ring/mix/resample
src/VoiceStudio.Dsp/          effect graph, F0, pitch adapter
src/VoiceStudio.Storage/      config/preset/recording metadata
src/VoiceStudio.Native/       only if ADR approves C++ fallback
tests/VoiceStudio.Core.Tests/
tests/VoiceStudio.Dsp.Tests/
tests/VoiceStudio.Integration.Tests/
assets/sounds/                3 original short assets + provenance
scripts/                      build/benchmark/package
docs/adr/                     architecture decisions
.github/workflows/            windows CI
```
Dependency direction App→Core + adapters (composition root); Core depends no WPF or hardware. Audio and Dsp use Core contracts; tests fake IAudioDeviceService, IAudioClock, IAudioSink. Avoid dependency cycles. Public interfaces include `IAudioDeviceService`, `IAudioSession`, `IDspGraph`, `IPitchProcessor`, `IRecorder`, `IPresetStore`. Unit tests synthetic signal generator; integration test actual audio devices separately. Do not assert capture/render success from mock.

## Failure & security
- Permission denied/device busy: preserve settings, clear error with Windows settings path, no retry loop. Device disconnect: stop, user restart. Default device changed: retain explicit ID, show warning; do not auto-switch to speakers. Cable missing: independent local path. Capture read 0, render underflow: silence, count; repeated failure stop safe.
- CPU overload: Safe buffer and lower quality optional, notify, do not automatically hide effects. Master mute and stop always work under DSP load. Do not allow monitor/cable feedback cycles; cannot detect all physical feedback; educate users.
- File load validation: extensions not trust; decoder try/catch, size limits, no path execution. Preset import JSON max 256 KiB, schema/clamp, no URL/commands. Recording path explicit, never overwrite, low disk check, partial recovery. Local log rotating bounded, no raw audio or transcript. No network/telemetry in MVP. App single-instance mutex per user. Do not install virtual driver or admin service.

## Architecture v2
Quick Check: chủ động ghi tối đa 10 giây vào RAM (dry/wet cùng nguồn), nghe A/B tuần tự qua output người dùng chọn, không route vào cable/record mặc định; bảng health check mic/clip/route, lỗi có hướng dẫn. Không tự lưu hay tự mở mic. Thêm 1 preset user lưu nhanh từ kết quả đã chỉnh; dùng engine hiện có. Dùng lại Core/adapters/store hiện có; thêm domain reducer/service thuần và fake-adapter tests trước UI. Chi tiết invariant và fallback trong docs/12; không thêm dependency nặng. Các thay đổi interface phải có ADR và test compatibility.
