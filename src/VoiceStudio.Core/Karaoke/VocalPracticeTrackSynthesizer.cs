namespace VoiceStudio.Core.Karaoke;

/// <summary>
/// Deterministically synthesizes a 100% royalty-free, zero-copyright-risk 16-second C Major (I–V–vi–IV)
/// warm electric-piano vocal practice backing track + synchronized LRC timeline in RAM (48 kHz mono float32).
/// Lets users test Karaoke playback, LRC lyrics sync, and C-Major Pitch Correction offline in 1 click.
/// </summary>
public static class VocalPracticeTrackSynthesizer
{
    public const int SampleRate = 48000;
    public const double DurationSeconds = 16.0;

    public static (float[] Samples48kMono, LrcDocument LyricsVi, LrcDocument LyricsEn) CreateCMajorPracticeBundle()
    {
        var totalSamples = (int)(SampleRate * DurationSeconds);
        var samples = new float[totalSamples];

        // 4 bars x 4.0 seconds (60 BPM quarter = 1s): C Major -> G Major -> A Minor -> F Major
        ReadOnlySpan<(double F1, double F2, double F3, double Bass)> chords =
        [
            (261.63, 329.63, 392.00, 130.81), // 00..04s: C Major (C3 - C4 E4 G4)
            (246.94, 293.66, 392.00, 98.00),  // 04..08s: G Major (G2 - B3 D4 G4)
            (220.00, 261.63, 329.63, 110.00), // 08..12s: A Minor (A2 - A3 C4 E4)
            (174.61, 220.00, 261.63, 87.31)   // 12..16s: F Major (F2 - F3 A3 C4)
        ];

        const int barSamples = SampleRate * 4;
        for (var bar = 0; bar < 4; bar++)
        {
            var chord = chords[bar];
            var barOffset = bar * barSamples;

            for (var i = 0; i < barSamples; i++)
            {
                var t = i / (double)SampleRate;

                // Soft electric-piano ADSR per 4s bar + gentle quarter-note pulse
                var attack = Math.Min(1.0, t / 0.045);
                var barRelease = t > 3.65 ? Math.Max(0.0, (4.0 - t) / 0.35) : 1.0;
                var beatPhase = t % 1.0;
                var pulse = 0.78 + (0.22 * Math.Exp(-beatPhase * 3.2));
                var env = attack * barRelease * pulse;

                var twoPiT = 2.0 * Math.PI * t;
                var bass = Math.Sin(twoPiT * chord.Bass) * 0.42;
                var v1 = Math.Sin(twoPiT * chord.F1) + (0.18 * Math.Sin(twoPiT * chord.F1 * 2.0));
                var v2 = Math.Sin(twoPiT * chord.F2) + (0.15 * Math.Sin(twoPiT * chord.F2 * 2.0));
                var v3 = Math.Sin(twoPiT * chord.F3) + (0.12 * Math.Sin(twoPiT * chord.F3 * 2.0));

                // Gentle peak around -9.5 dBFS (0.33f) so vocals sit cleanly on top without crowding headroom
                var mixed = (bass + ((v1 + v2 + v3) * 0.30)) * env * 0.26;
                samples[barOffset + i] = (float)Math.Clamp(mixed, -0.45, 0.45);
            }
        }

        const string lrcVi = """
            [00:00.00]♪ Hợp âm Đô Trưởng (C Major: Đô - Mi - Sol) — Thử hát nốt dài giữ hơi ♪
            [00:04.00]♪ Hợp âm Sol Trưởng (G Major: Si - Rê - Sol) — Quan sát nốt trên Pitch Correction ♪
            [00:08.00]♪ Hợp âm La Thứ (A Minor: La - Đô - Mi) — Cảm nhận độ vang Reverb & Echo ♪
            [00:12.00]♪ Hợp âm Fa Trưởng (F Major: Fa - La - Đô) — Kết câu êm và không lo vỡ tiếng ♪
            """;

        const string lrcEn = """
            [00:00.00]♪ C Major Chord (C4 - E4 - G4) — Sing a steady sustained vowel ♪
            [00:04.00]♪ G Major Chord (B3 - D4 - G4) — Watch real-time Pitch Correction notes ♪
            [00:08.00]♪ A Minor Chord (A3 - C4 - E4) — Hear smooth Vocal Reverb & Echo ♪
            [00:12.00]♪ F Major Chord (F3 - A3 - C4) — Resolve gently with -1 dBFS safety ♪
            """;

        return (samples, LrcDocument.Parse(lrcVi), LrcDocument.Parse(lrcEn));
    }
}
