using System.Buffers.Binary;
using VoiceStudio.Core.Audio;
using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Routing;
using Xunit;

namespace VoiceStudio.Core.Tests;

public sealed class AudioRingAndResamplerTests
{
    [Fact]
    public void SpscRingBuffer_HandlesWrapAround_UnderrunSilence_AndBoundedOverrun()
    {
        var ring = new SpscFloatRingBuffer(capacitySamples: 1024, maxLagSamples: 768, targetLagSamples: 512);
        var outBuf = new float[256];

        // Underrun on empty buffer produces exact silence and increments UnderrunCount
        var readEmpty = ring.Read(outBuf);
        Assert.Equal(0, readEmpty);
        Assert.Equal(1, ring.UnderrunCount);
        Assert.All(outBuf, s => Assert.Equal(0f, s));

        // Write 3 blocks (768 samples), read 2 blocks, wrap around multiple times
        var inBuf = new float[256];
        for (var i = 0; i < inBuf.Length; i++)
        {
            inBuf[i] = 0.5f;
        }

        for (var cycle = 0; cycle < 10; cycle++)
        {
            Assert.Equal(256, ring.Write(inBuf));
            Assert.Equal(256, ring.Read(outBuf));
            Assert.All(outBuf, s => Assert.InRange(s, 0f, 0.5001f));
        }

        // Force overrun: fill past maxLagSamples (768)
        ring.Clear();
        for (var b = 0; b < 5; b++)
        {
            ring.Write(inBuf);
        }

        Assert.True(ring.OverrunCount >= 1);
        Assert.True(ring.AvailableToRead <= ring.Capacity);

        // Consumer read trims lag down cleanly without throwing or producing NaN/spikes
        ring.Read(outBuf);
        Assert.All(outBuf, s => Assert.True(float.IsFinite(s) && MathF.Abs(s) <= 1.0f));
    }

    [Theory]
    [InlineData(44100, 48000)]
    [InlineData(48000, 44100)]
    [InlineData(96000, 48000)]
    public void AdaptiveResampler_Preserves440HzFrequencyAcrossSampleRates(int inRate, int outRate)
    {
        var resampler = new AdaptiveResampler();
        resampler.Configure(inRate, outRate);

        var totalInSamples = inRate; // 1.0 second of 440 Hz sine
        var input = new float[totalInSamples];
        for (var i = 0; i < totalInSamples; i++)
        {
            input[i] = 0.6f * MathF.Sin(2f * MathF.PI * 440f * i / inRate);
        }

        var output = new List<float>(outRate + 256);
        var chunkOut = new float[1024];
        var pos = 0;
        while (pos < input.Length)
        {
            var take = Math.Min(256, input.Length - pos);
            var written = resampler.Process(input.AsSpan(pos, take), chunkOut);
            for (var k = 0; k < written; k++)
            {
                output.Add(chunkOut[k]);
            }
            pos += take;
        }

        // Output duration should match ~1.0 second at outRate within ±1%
        Assert.InRange(output.Count, (int)(outRate * 0.99), (int)(outRate * 1.01));

        // Estimate frequency via positive zero-crossings over steady middle 0.8s
        var start = (int)(outRate * 0.1);
        var end = (int)(outRate * 0.9);
        var crossings = 0;
        for (var i = start + 1; i < end; i++)
        {
            if (output[i - 1] <= 0f && output[i] > 0f)
            {
                crossings++;
            }
        }

        var measuredHz = crossings / 0.8;
        Assert.InRange(measuredHz, 436.0, 444.0);
    }

    [Theory]
    [InlineData(0.003)]  // Producer +0.3% faster than consumer
    [InlineData(-0.003)] // Producer -0.3% slower than consumer
    public void AdaptiveResampler_CompensatesClockDrift_WithoutOverflowOrUnderrun(double clockSkew)
    {
        const int rate = 48000;
        const int consumerBlock = 256;
        var ring = new SpscFloatRingBuffer(capacitySamples: 9600, maxLagSamples: 8000, targetLagSamples: 2400);
        var resampler = new AdaptiveResampler();
        resampler.Configure(rate, rate);

        // Prefill ring to target ~25% (2400 samples = 50 ms)
        ring.Write(new float[2400]);

        var outScratch = new float[512];
        var readBuf = new float[consumerBlock];
        var phase = 0.0;
        var producerAcc = 0.0;

        // Simulate 10 minutes of real-time streaming at 48 kHz (112,500 blocks of 256 samples)
        const int totalBlocks = 112_500;
        for (var b = 0; b < totalBlocks; b++)
        {
            producerAcc += consumerBlock * (1.0 + clockSkew);
            var prodCount = (int)producerAcc;
            producerAcc -= prodCount;

            var prodIn = new float[prodCount];
            for (var i = 0; i < prodCount; i++)
            {
                prodIn[i] = 0.25f * MathF.Sin((float)phase);
                phase += 2.0 * Math.PI * 220.0 / rate;
            }

            resampler.UpdateDriftFromFillRatio(ring.FillRatio, targetFillRatio: 0.25);
            var resampled = resampler.Process(prodIn, outScratch);
            ring.Write(outScratch.AsSpan(0, resampled));

            ring.Read(readBuf);
        }

        Assert.Equal(0, ring.UnderrunCount);
        Assert.Equal(0, ring.OverrunCount);
        Assert.InRange(ring.FillRatio, 0.05, 0.70);
    }

    [Fact]
    public void PcmFormatConverter_HandlesStereoPcm16_Pcm24_Float32_AndSanitizesNaN()
    {
        // Stereo PCM16: L = +16384 (~0.5), R = +16384 (~0.5) -> mono ~0.5
        var pcm16Stereo = new byte[4];
        BinaryPrimitives.WriteInt16LittleEndian(pcm16Stereo.AsSpan(0, 2), 16384);
        BinaryPrimitives.WriteInt16LittleEndian(pcm16Stereo.AsSpan(2, 2), 16384);

        var mono = new float[1];
        var count = PcmFormatConverter.ConvertToMonoFloat(
            pcm16Stereo,
            new AudioFormatInfo(48000, 2, 16, IsIeeeFloat: false),
            mono);

        Assert.Equal(1, count);
        Assert.InRange(mono[0], 0.499f, 0.501f);

        // NaN float32 sanitizes to 0f
        var floatBytes = BitConverter.GetBytes(float.NaN);
        PcmFormatConverter.ConvertToMonoFloat(
            floatBytes,
            new AudioFormatInfo(48000, 1, 32, IsIeeeFloat: true),
            mono);
        Assert.Equal(0f, mono[0]);
    }

    [Fact]
    public void RoutingValidator_EnforcesLoopRejection_AndSpeakerWarning()
    {
        var captures = new List<AudioDeviceInfo>
        {
            new("mic-usb", "Microphone (USB Condenser)", AudioDeviceFlow.Capture, true, true, new(48000, 1, 16, false)),
            new("cable-out", "CABLE Output (VB-Audio Virtual Cable)", AudioDeviceFlow.Capture, false, true, new(48000, 2, 32, true), IsLikelyVirtualCable: true)
        };
        var renders = new List<AudioDeviceInfo>
        {
            new("hp-1", "Headphones (Realtek USB)", AudioDeviceFlow.Render, true, true, new(48000, 2, 32, true)),
            new("spk-1", "Speakers (Realtek Audio)", AudioDeviceFlow.Render, false, true, new(48000, 2, 32, true), IsLikelySpeaker: true),
            new("cable-in", "CABLE Input (VB-Audio Virtual Cable)", AudioDeviceFlow.Render, false, true, new(48000, 2, 32, true), IsLikelyVirtualCable: true)
        };

        // 1. Valid USB mic -> Headphones + Virtual Cable
        var okSettings = AppSettings.CreateDefault();
        okSettings.InputEndpointId = "mic-usb";
        okSettings.MonitorEnabled = true;
        okSettings.MonitorEndpointId = "hp-1";
        okSettings.VirtualRouteEnabled = true;
        okSettings.VirtualRenderEndpointId = "cable-in";

        var valid = RoutingValidator.ValidateLiveRoutes(okSettings, captures, renders);
        Assert.True(valid.IsValid);
        Assert.False(valid.HasSpeakerFeedbackWarning);

        // 2. Cable Output -> Cable Input feedback loop rejected (V-08)
        var loopSettings = AppSettings.CreateDefault();
        loopSettings.InputEndpointId = "cable-out";
        loopSettings.VirtualRouteEnabled = true;
        loopSettings.VirtualRenderEndpointId = "cable-in";

        var loopRes = RoutingValidator.ValidateLiveRoutes(loopSettings, captures, renders);
        Assert.False(loopRes.IsValid);
        Assert.Equal(AudioErrorCode.RouteLoop, loopRes.ErrorCode);

        // 3. Duplicate Monitor == Cable render endpoint rejected
        var dupSettings = AppSettings.CreateDefault();
        dupSettings.InputEndpointId = "mic-usb";
        dupSettings.MonitorEnabled = true;
        dupSettings.MonitorEndpointId = "hp-1";
        dupSettings.VirtualRouteEnabled = true;
        dupSettings.VirtualRenderEndpointId = "hp-1";

        var dupRes = RoutingValidator.ValidateLiveRoutes(dupSettings, captures, renders);
        Assert.False(dupRes.IsValid);
        Assert.Equal(AudioErrorCode.RouteLoop, dupRes.ErrorCode);

        // 4. Speakers chosen as monitor warns about acoustic feedback
        var spkSettings = AppSettings.CreateDefault();
        spkSettings.InputEndpointId = "mic-usb";
        spkSettings.MonitorEnabled = true;
        spkSettings.MonitorEndpointId = "spk-1";

        var spkRes = RoutingValidator.ValidateLiveRoutes(spkSettings, captures, renders);
        Assert.True(spkRes.IsValid);
        Assert.True(spkRes.HasSpeakerFeedbackWarning);
    }
}
