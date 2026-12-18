using NAudio.CoreAudioApi;
using NAudio.Wave;
using VoiceStudio.Core.Audio;
using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Diagnostics;
using VoiceStudio.Core.Interfaces;
using VoiceStudio.Core.Routing;

namespace VoiceStudio.Audio;

public sealed record CableProbeResult(
    bool CableCaptureFound,
    bool SignalDetected,
    float PeakDbfs,
    float RmsDbfs,
    string MessageVi,
    string MessageEn);

/// <summary>
/// Built-in read-only Virtual Cable Capture receiver probe (docs/12_MVP_REFINEMENT.md).
/// Listens to the external Virtual Cable's Capture side (e.g. "CABLE Output") for 3.5 seconds when user explicitly clicks test,
/// verifying whether processed audio is actually crossing the third-party virtual cable driver without saving or forwarding audio.
/// </summary>
public sealed class CableLoopbackProbe
{
    private readonly IAudioDeviceService _deviceService;
    private readonly IAppLogger? _logger;

    public CableLoopbackProbe(IAudioDeviceService deviceService, IAppLogger? logger = null)
    {
        _deviceService = deviceService ?? throw new ArgumentNullException(nameof(deviceService));
        _logger = logger;
    }

    public async Task<CableProbeResult> ProbeVirtualCableCaptureAsync(
        string? activeInputMicId,
        TimeSpan duration,
        CancellationToken cancellationToken)
    {
        var captures = _deviceService.EnumerateDevices(AudioDeviceFlow.Capture);
        var renders = _deviceService.EnumerateDevices(AudioDeviceFlow.Render);
        var diag = VirtualCableAdvisor.Inspect(captures, renders);

        var cableCapture = diag.MatchingCaptureEndpoint
            ?? captures.FirstOrDefault(c => c.IsAvailable && (c.IsLikelyVirtualCable || RoutingValidator.IsLikelyVirtualCableName(c.FriendlyName)));

        if (cableCapture is null)
        {
            return new CableProbeResult(
                CableCaptureFound: false,
                SignalDetected: false,
                PeakDbfs: -120f,
                RmsDbfs: -120f,
                MessageVi: "Chưa phát hiện đầu thu cáp ảo (ví dụ: CABLE Output) trên hệ thống. Hãy cài đặt VB-CABLE trước.",
                MessageEn: "No Virtual Cable capture endpoint (e.g., CABLE Output) found on this PC. Install VB-CABLE first.");
        }

        if (string.Equals(cableCapture.EndpointId, activeInputMicId, StringComparison.Ordinal))
        {
            return new CableProbeResult(
                CableCaptureFound: true,
                SignalDetected: false,
                PeakDbfs: -120f,
                RmsDbfs: -120f,
                MessageVi: "Đầu thu cáp ảo đang bị chọn làm Mic đầu vào — hãy chọn Mic thật ở thanh Input trước khi kiểm tra.",
                MessageEn: "Virtual Cable capture is currently selected as Input Mic — choose a real Microphone first.");
        }

        MMDevice? device = null;
        WasapiRecorder? recorder = null;

        try
        {
            using var enumerator = new MMDeviceEnumerator();
            device = enumerator.GetDevice(cableCapture.EndpointId);
            recorder = new WasapiRecorderBuilder()
                .WithDevice(device)
                .WithSharedMode()
                .WithEventSync()
                .WithBufferLength(40)
                .Build();

            var fmt = WasapiFormatHelper.TryConvertWaveFormat(recorder.WaveFormat);
            if (!WasapiFormatHelper.IsSupportedPcmOrFloat(fmt))
            {
                return new CableProbeResult(
                    true, false, -120f, -120f,
                    $"Định dạng đầu thu '{cableCapture.FriendlyName}' không tương thích.",
                    $"Unsupported capture format on '{cableCapture.FriendlyName}'.");
            }

            var scratch = new float[8192];
            var maxPeak = 0f;
            var totalSq = 0.0;
            long totalSamples = 0;

            void OnData(ReadOnlySpan<byte> buf, AudioClientBufferFlags flags, long pos, long qpc)
            {
                if (buf.IsEmpty || (flags & AudioClientBufferFlags.Silent) != 0)
                {
                    return;
                }

                var fb = PcmFormatConverter.BytesPerFrame(fmt!);
                var frames = Math.Min(buf.Length / fb, scratch.Length);
                if (frames <= 0) return;

                var slice = scratch.AsSpan(0, frames);
                PcmFormatConverter.ConvertToMonoFloat(buf[..(frames * fb)], fmt!, slice);

                var localPeak = 0f;
                var localSq = 0.0;
                for (var i = 0; i < frames; i++)
                {
                    var a = MathF.Abs(slice[i]);
                    if (a > localPeak) localPeak = a;
                    localSq += a * a;
                }

                if (localPeak > maxPeak) maxPeak = localPeak;
                totalSq += localSq;
                Interlocked.Add(ref totalSamples, frames);
            }

            recorder.DataAvailable += OnData;
            recorder.StartRecording();

            var clampedWait = TimeSpan.FromMilliseconds(Math.Clamp(duration.TotalMilliseconds, 500, 6000));
            await Task.Delay(clampedWait, cancellationToken).ConfigureAwait(false);

            recorder.DataAvailable -= OnData;
            SafeGuard.TryHardwareStop(recorder.StopRecording, _logger, "CableProbe.Stop");

            var peakDb = maxPeak > 1e-6f ? 20f * MathF.Log10(maxPeak) : -120f;
            var count = Math.Max(1L, Interlocked.Read(ref totalSamples));
            var rms = (float)Math.Sqrt(totalSq / count);
            var rmsDb = rms > 1e-6f ? 20f * MathF.Log10(rms) : -120f;
            var detected = peakDb > -55.0f;

            return detected
                ? new CableProbeResult(
                    true, true, peakDb, rmsDb,
                    $"Xác nhận '{cableCapture.FriendlyName}' ĐÃ NHẬN tín hiệu âm thanh (Đỉnh: {peakDb:F1} dBFS)! Discord/Meet có thể thu tốt.",
                    $"Confirmed '{cableCapture.FriendlyName}' RECEIVED audio signal (Peak: {peakDb:F1} dBFS)! Ready for Discord/Meet.")
                : new CableProbeResult(
                    true, false, peakDb, rmsDb,
                    $"Chưa thấy tín hiệu trên '{cableCapture.FriendlyName}' ({peakDb:F0} dBFS). Hãy bật Live + tích Virtual Mic và nói thử vào Mic.",
                    $"No signal detected on '{cableCapture.FriendlyName}' ({peakDb:F0} dBFS). Start Live, enable Virtual Mic, and speak into your Mic.");
        }
        catch (OperationCanceledException)
        {
            return new CableProbeResult(true, false, -120f, -120f, "Đã hủy kiểm tra cáp ảo.", "Virtual cable check cancelled.");
        }
        catch (Exception ex)
        {
            _logger?.Warn($"Virtual cable probe failed: {ex.Message}");
            return new CableProbeResult(
                true, false, -120f, -120f,
                $"Không thể mở đầu thu '{cableCapture.FriendlyName}': {ex.Message}",
                $"Could not open '{cableCapture.FriendlyName}': {ex.Message}");
        }
        finally
        {
            if (recorder is not null)
            {
                SafeGuard.TryHardwareStop(recorder.StopRecording, _logger, "CableProbe.FinallyStop");
                SafeGuard.TryDispose(recorder, _logger, "CableProbe.FinallyDispose");
            }
            SafeGuard.TryDispose(device, _logger, "CableProbe.Device");
        }
    }
}
