using VoiceStudio.Core.Audio;
using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Diagnostics;
using VoiceStudio.Core.Routing;
using Xunit;

namespace VoiceStudio.Core.Tests;

public sealed class DiagnosticsAndConcurrencyTests
{
    [Fact]
    public void DiagnosticsReportBuilder_RedactsRawEndpointIds_AndExcludesPlaintextUserPaths()
    {
        const string rawMicGuid = "{0.0.1.00000000}.{d8f4e2a1-9c77-4b11-88aa-123456789abc}";
        const string rawHpGuid = "{0.0.0.00000000}.{a1b2c3d4-5566-4777-9988-fedcba987654}";
        const string secretUserPath = @"C:\Users\NguyenVanSecret\Documents\PrivateVoiceRecordings";

        var settings = AppSettings.CreateDefault();
        settings.InputEndpointId = rawMicGuid;
        settings.MonitorEndpointId = rawHpGuid;
        settings.RecordingDirectory = secretUserPath;

        var report = DiagnosticsReportBuilder.BuildRedactedReport(
            appVersion: "0.9.5-rc.2",
            settings: settings,
            engineState: EngineState.Live,
            recordState: RecordState.Idle,
            lastError: AudioErrorCode.None,
            meter: new MeterSnapshot(-10f, -16f, -8f, -14f, ClipCount: 0, UnderrunCount: 0, OverrunCount: 0, LatencyMs: 28.5),
            pitch: PitchTelemetry.Inactive,
            negotiatedIn: new AudioFormatInfo(48000, 1, 32, true),
            negotiatedMon: new AudioFormatInfo(48000, 2, 32, true),
            negotiatedCable: null,
            captureCount: 2,
            renderCount: 3,
            virtualCableDetected: false);

        // Must never leak raw hardware GUIDs or personal user directory names
        Assert.DoesNotContain(rawMicGuid, report, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("d8f4e2a1", report, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(rawHpGuid, report, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("NguyenVanSecret", report, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(secretUserPath, report, StringComparison.OrdinalIgnoreCase);

        // Contains deterministic ep_<8hex> hashes and none for unset VirtualRenderEndpointId
        var expectedMicHash = DiagnosticsReportBuilder.RedactId(rawMicGuid);
        Assert.StartsWith("ep_", expectedMicHash);
        Assert.Equal(11, expectedMicHash.Length); // "ep_" + 8 hex chars
        Assert.Contains(expectedMicHash, report);
        Assert.Contains("VirtualEndptHash:  none", report);
    }

    [Fact]
    public void AudioHealthCheck_DetectsBluetoothHandsFree_InBothVietnameseAndEnglish()
    {
        Assert.True(RoutingValidator.IsLikelyBluetoothName("Headset (AirPods Pro Hands-Free AG Audio)"));
        Assert.False(RoutingValidator.IsLikelyBluetoothName("Microphone (Realtek High Definition Audio)"));

        var captures = new List<AudioDeviceInfo>
        {
            new("bt-mic", "Headset (AirPods Hands-Free)", AudioDeviceFlow.Capture, true, true, new(16000, 1, 16, false), IsLikelyBluetooth: true)
        };
        var renders = new List<AudioDeviceInfo>
        {
            new("hp-wired", "Headphones (USB Audio)", AudioDeviceFlow.Render, true, true, new(48000, 2, 32, true))
        };

        var settings = AppSettings.CreateDefault();
        settings.InputEndpointId = "bt-mic";
        settings.MonitorEndpointId = "hp-wired";

        var viReport = AudioHealthCheckService.Evaluate(settings, captures, renders, EngineState.Off, AudioErrorCode.None, MeterSnapshot.Silent, null, isEn: false);
        var enReport = AudioHealthCheckService.Evaluate(settings, captures, renders, EngineState.Off, AudioErrorCode.None, MeterSnapshot.Silent, null, isEn: true);

        var viBt = Assert.Single(viReport.Items, i => i.Id == "mic");
        var enBt = Assert.Single(enReport.Items, i => i.Id == "mic");
        Assert.Equal(HealthSeverity.Warning, viBt.Severity);
        Assert.Equal(HealthSeverity.Warning, enBt.Severity);
        Assert.Contains("Bluetooth", viBt.StatusTextVi);
        Assert.Contains("Hands-Free", enBt.GuidanceVi);
    }

    [Fact]
    public async Task SpscFloatRingBuffer_ConcurrentProducerConsumerStress_ZeroCorruptionOrException()
    {
        var ring = new SpscFloatRingBuffer(capacitySamples: 8192, maxLagSamples: 6144, targetLagSamples: 3072);
        const int totalBlocks = 4000;
        const int blockSize = 128;

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var producerDone = false;

        var producer = Task.Run(() =>
        {
            var buf = new float[blockSize];
            for (var b = 0; b < totalBlocks; b++)
            {
                for (var i = 0; i < blockSize; i++)
                {
                    buf[i] = 0.5f * MathF.Sin(0.02f * ((b * blockSize) + i));
                }
                ring.Write(buf);
                if (b % 32 == 0)
                {
                    Thread.SpinWait(40);
                }
            }
            Volatile.Write(ref producerDone, true);
        }, cts.Token);

        var consumer = Task.Run(() =>
        {
            var outBuf = new float[blockSize];
            var totalReadSamples = 0L;
            while (!Volatile.Read(ref producerDone) || ring.AvailableToRead >= blockSize)
            {
                var got = ring.Read(outBuf);
                totalReadSamples += got;
                for (var i = 0; i < outBuf.Length; i++)
                {
                    Assert.True(float.IsFinite(outBuf[i]));
                    Assert.InRange(outBuf[i], -1.0f, 1.0f);
                }
            }
            return totalReadSamples;
        }, cts.Token);

        await Task.WhenAll(producer, consumer);
        var readTotal = await consumer;
        Assert.True(readTotal > 0);
        Assert.InRange(ring.AvailableToRead, 0, ring.Capacity);
    }

    [Fact]
    public async Task SoundboardEngine_ConcurrentTriggerStopAndRenderMix_IsThreadSafe()
    {
        var board = new SoundboardEngine();
        string[] ids = [SoundboardSynthesizer.ChimeId, SoundboardSynthesizer.ClapId, SoundboardSynthesizer.BeepId];
        var running = true;

        var uiHammerTask = Task.Run(() =>
        {
            for (var i = 0; i < 1500; i++)
            {
                board.Trigger(ids[i % ids.Length]);
                if (i % 19 == 0)
                {
                    board.StopAll();
                }
            }
            Volatile.Write(ref running, false);
        });

        var audioThreadTask = Task.Run(() =>
        {
            var block = new float[256];
            var blocksRendered = 0;
            while (Volatile.Read(ref running) || blocksRendered < 200)
            {
                board.ReadMono48k(block);
                for (var i = 0; i < block.Length; i++)
                {
                    Assert.True(float.IsFinite(block[i]));
                    Assert.InRange(block[i], -SoundboardEngine.SafetyCeilingLinear - 1e-5f, SoundboardEngine.SafetyCeilingLinear + 1e-5f);
                }
                blocksRendered++;
            }
        });

        await Task.WhenAll(uiHammerTask, audioThreadTask);
    }

    [Fact]
    public void SettingsValidator_PreservesRefinementFields_AndDefaultsCleanly()
    {
        var raw = AppSettings.CreateDefault();
        raw.OnboardingCompleted = true;
        raw.ReduceMotion = true;
        raw.Voice.DeEsserEnabled = false;

        var res = SettingsValidator.ValidateAndNormalize(raw);
        Assert.True(res.Settings.OnboardingCompleted);
        Assert.Equal(true, res.Settings.ReduceMotion);
        Assert.False(res.Settings.Voice.DeEsserEnabled);
    }
}
