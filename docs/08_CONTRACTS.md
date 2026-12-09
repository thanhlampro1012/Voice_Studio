# 08 — Contracts Voice Studio

## Config and presets
`contracts/default-settings.json` là mẫu v1, không phải dữ liệu app. Store `%LOCALAPPDATA%/VoiceStudio/settings.json`, `presets/*.json`, `recordings-index.json`; record to user-chosen folder (default Music/Voice Studio), only owned files. Atomic writes, schemaVersion required, validate types; missing optional default; unknown fields ignored only for same schema; reject newer schema with backup. User preset ID UUID, name max 64, no path from name; import cap 256 KiB and max 100 presets. Factory preset ID fixed; factory cannot delete. Numbers finite, clamp or reject invalid import explicitly.

| Parameter | Range / default | Meaning |
|---|---|---|
| inputGainDb | -24..+12 / 0 | dB, smoothing 10–50 ms |
| pitchSemitones | -12..+12 / 0 | ratio `2^(st/12)`; no clone |
| gateThresholdDb | -80..-20 / -55 | RMS gate with attack/release/hysteresis; optional off |
| eqLow/Mid/HighDb | -12..+12 / 0 | fixed bands, stable coefficients |
| compressorThresholdDb | -40..0 / -18 | ratio 1..8 (default 2), smoothing |
| echoDelayMs, feedback, wet | 50..500, 0..0.55, 0..0.5 | bounded, no runaway |
| reverbWet | 0..0.5 / 0 | bounded short algorithm |
| limiterCeilingDbfs | -1 fixed | sample peak guard, sanitize NaN/Inf |
| correction | enabled false, key C, scale chromatic/major/minor, strength 0..1, retuneMs 30..250 | singing only, no correction of backing |
| output volumes | 0..1 / 0.5 | monitor off default; separate backing/board |

Factory: Clean pitch0, EQ flat, gate/compressor subtle; Deep -3st +low2; Bright +3st +high2; Robot ring modulation wet ≤0.5; Radio band-pass +comp; Karaoke pitch0, reverb0.18, echo0.12, correction opt-in. Tune after listening tests. No brand/person imitation. Expose effect disabled if actual not built only in dev. Format float32 [-1,1], interleaved output, sample rate negotiated; frames vs samples clearly distinguish.

## Engine states and invariants
- `Off`: no device handles; `Starting`: cancellation safe; `Live`: capture + at least valid configured route or meter-only explicit test; `Stopping`: no new buffers/requests; `Error`: cleanup done, reason shown, Retry returns Off→Start. MasterMute separate atomic state; RecordState Idle→Recording→Finalizing→Idle/Error. `Start` idempotent, `Stop` always allowed; single session/generation. Exit, lock/sleep/disconnect force stop and finalize partial; resume stays Off. Tray shows status; never auto-start audio on app launch.
- Routing: capture mic only -> DSP -> wet voice. Master mute zeros every route (including backing/soundboard) with short ramp. Monitor = voice + backing + soundboard as selected, off default. Cable = voice only default, explicit opt-in for backing/board. Recording = wet voice only default, explicit opt-in for mix. Mic input mute (if separate UI control) zeros only mic; master mute zeros all. Stop flush queues and no later samples. Bypass = dry voice still safety limiter; never bypass limiter. Reject input/output loop risk and duplicate monitor/cable render selection.
- Recording: `rec_yyyyMMdd_HHmmss_<random>.wav.partial` in user folder; upon success finalize valid RIFF/WAV then rename `.wav` atomically on same volume. On crash show recover/discard option; validate header/sample bytes, salvage only supported PCM if feasible, never silently pretend file complete. Stop before classic WAV 2 GiB limit. No auto-upload. Playback uses monitor selection only, no mic activation, master mute respected.
- Pitch correction: F0 in voiced 70–500 Hz initial range, confidence gate; nearest allowed MIDI note `69 + 12*log2(f/440)`, target cents error; correction strength 0→bypass, 1→target with smoothing, limit correction ±2 st for safety/naturalness, no correction on unvoiced. Synthetic steady tone ±30 cents target within ±15 cents after settle at 100% strength, assess artifacts via human listening. P0 supports chromatic, major, natural minor. Manual pitch and correction order explicit (correction then transpose); display note before transpose. Test target and frame delay, not just algorithm output.
- IPC none. Interfaces use CancellationToken and typed error codes: `MIC_DENIED`, `DEVICE_MISSING`, `DEVICE_BUSY`, `FORMAT_UNSUPPORTED`, `ROUTE_LOOP`, `BUFFER_OVERRUN`, `DECODE_ERROR`, `DISK_FULL`, `CONFIG_INVALID`; user text localized, safe log with no sample data. Optional logs ≤5 MiB total rotating.

## Contract bổ sung v2 — F-V11
Quick Check: chủ động ghi tối đa 10 giây vào RAM (dry/wet cùng nguồn), nghe A/B tuần tự qua output người dùng chọn, không route vào cable/record mặc định; bảng health check mic/clip/route, lỗi có hướng dẫn. Không tự lưu hay tự mở mic. Thêm 1 preset user lưu nhanh từ kết quả đã chỉnh; dùng engine hiện có. Invariant chi tiết trong docs/12. Schema version vẫn v1 nếu chỉ thêm optional backward-compatible fields; migration/validation test bắt buộc trước release; không ghi raw audio/frame vào log. Các mặc định JSON là mẫu thiết kế, không phải app data.

QuickCheckState Idle→Capturing→Ready→PlayingDry/PlayingWet→Idle/Error. Capture ≤10s explicitly, then release capture before replay; mutually exclusive with Live/Recording, RAM-only dry/wet ≤4 MiB at 48k mono, no cable, no file; master mute and route limiter apply. Capture completion or explicit Finish transitions Ready, releases mic and retains RAM sample for A/B. Global Stop, Cancel, Close Quick Check, Exit or device loss clears buffer and releases output; Stop playback alone returns Ready. No background capture or persistent sample.
