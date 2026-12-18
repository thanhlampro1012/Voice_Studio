# ADR-002 — M1 Real-Time WASAPI Engine & WSOLA vs STFT Pitch Processor Spike

- **Title:** M1 Real-Time WASAPI Architecture & Managed Zero-Alloc WSOLA Pitch Processor Selection
- **Status:** PROPOSED (verified by automated M1 Release spike benchmarks; pending physical loopback & Owner approval)
- **Date:** 2026-12-18
- **Author:** Antigravity (Primary Developer)

## Problem & Constraints (`M1`: `V02`, `V03`, `V04`, `V17`)
Before investing in the full M2 DSP chain and M4 UI, Milestone M1 (`V17` / `V-18`) requires proving:
1. Shared-mode event-driven WASAPI capture/render architecture with bounded lock-free ring buffers, clock-drift compensation (`±0.5%`), route-loop prevention, and safe device-disconnect handling.
2. Pitch-shifting feasibility (`±12` semitones) meeting `V-03` (`220 Hz -> 440/110 Hz ±2%`), `docs/05_PERFORMANCE.md` live latency (`<= 120 ms` pitch, `<= 160 ms` singing), and low-spec CPU budgets without unnecessary native C++ DLL dependencies unless managed DSP fails.

## Alternatives & Measured Evidence (.NET 10.0.16 Release x64, Ryzen 5 7535HS, 48 kHz mono, 256-sample blocks = 5.333 ms period)

| Engine | `+12 st` Peak (`440 Hz`) | `-12 st` Peak (`110 Hz`) | Algorithmic Latency | Block-256 CPU `p50` | Block-256 CPU `p95` | Heap Alloc / Block |
|---|---|---|---|---|---|---|
| **`WsolaPitchProcessor`** (Managed Dual-Head WSOLA + Hermite4) | `440.00 Hz` (`0.00%` err) | `110.00 Hz` (`0.00%` err) | **`844` samples (`17.58 ms`)** | `0.023–0.039 ms` | **`0.041–0.156 ms`** (`< 3%` of block budget) | **`0 B`** |
| **`SmbPitchProcessor`** (NAudio STFT Phase Vocoder, FFT 2048, osamp 4) | `440.00 Hz` (`0.00%` err) | `110.00 Hz` (`0.00%` err) | `1536` samples (`32.00 ms`) | `0.083–0.339 ms` | `0.768–1.473 ms` (`~28%` of block budget) | Internal FFT buffers |
| **`Signalsmith Stretch`** (Native C++ MIT fallback) | Not required yet | Not required yet | Typically `20–40 ms` | Native C ABI | Deferred unless human listening fails | Native heap |

### Local Windows Endpoint & Virtual Cable Probe (`WasapiDeviceService`, read-only)
- Detected active endpoints on development machine:
  - Render: `Headphones (Realtek(R) Audio)` (`48000 Hz, 2ch, Float32`, default), `Speakers (Realtek(R) Audio)` (`48000 Hz, 2ch, Float32`).
  - Capture: `Microphone (Realtek(R) Audio)` (`48000 Hz, 2ch, Float32`, default), `Microphone Array (Realtek(R) Audio)` (`48000 Hz, 2ch, Float32`).
  - Third-party signed Virtual Audio Cable (`VB-CABLE`): **Not installed** on dev machine (`VirtualCableInstalled=False`) → external receiver E2E test (`V-18` / `V-07`) honestly marked `BLOCKED` pending signed cable installation by Owner, while local mode & route validation (`RoutingValidator`) operate completely independently.

## Decision, Rationale, Impact & Rollback
1. **Select `WsolaPitchProcessor` as the primary managed `IPitchProcessor`** for M2 (`V06` Voice Pitch & `V07` Singing Pitch Correction):
   - Cuts algorithmic pitch delay nearly in half (`17.58 ms` vs `32.00 ms`), leaving ample headroom for WASAPI shared-mode buffers (`~15–20 ms` each side) to stay comfortably within the `<= 120 ms` live pitch budget.
   - Uses **~10x less CPU** (`p95 <= 0.16 ms` per `5.33 ms` block) and **zero heap allocations**, directly supporting low-end 4-thread student laptops without shipping a native C++ DLL or requiring VC++ Redistributable.
2. **Retain `SmbPitchProcessor` behind `IPitchProcessor`** in `VoiceStudio.Audio` for regression benchmarking and fallback comparison.
3. **Adopt Bounded PI Drift Control (`±0.5%`) in `AdaptiveResampler`** paired with lock-free `SpscFloatRingBuffer`: verified across `+0.3%` and `-0.3%` clock skews over 10+ minutes simulated streaming with `0` underruns and `0` overruns.
4. **Rollback:** Because all pitch engines implement `IPitchProcessor`, switching to `SmbPitchProcessor` or an MIT native C++ wrapper requires zero changes to `VoiceStudio.Core` or UI contracts.
