# Soundboard Original Audio Assets — Provenance & License

All 3 audio assets in `assets/sounds/` (`chime.wav`, `clap.wav`, `beep.wav`) are **100% first-party mathematically synthesized original works** generated deterministically from `VoiceStudio.Core.Audio.SoundboardSynthesizer` (no external samples, no copyrighted recordings, no third-party sound packs).

| File | Duration | Format | Synthesis Method | License |
|---|---|---|---|---|
| `chime.wav` | `0.60 s` | 48,000 Hz, 16-bit PCM Mono | Additive/FM C5–G5–E6 bell arpeggio with exponential decay | MIT / CC0-1.0 |
| `clap.wav` | `0.34 s` | 48,000 Hz, 16-bit PCM Mono | Multi-burst (0/11/22 ms) resonant band-passed deterministic PRNG noise | MIT / CC0-1.0 |
| `beep.wav` | `0.28 s` | 48,000 Hz, 16-bit PCM Mono | 880 Hz pure sine tone with 8 ms raised-cosine fade-in/out | MIT / CC0-1.0 |

Total unpacked size: `< 120 KiB` (well within the `< 1 MiB` budget in `docs/05_PERFORMANCE.md`).
