using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Routing;

namespace VoiceStudio.Core.Diagnostics;

public enum HealthSeverity
{
    Ok = 0,
    Warning = 1,
    ActionRequired = 2
}

public sealed record HealthCheckItem(
    string Id,
    string TitleVi,
    string TitleEn,
    HealthSeverity Severity,
    string StatusTextVi,
    string GuidanceVi,
    string? StatusTextEn = null,
    string? GuidanceEn = null)
{
    public string GetTitle(bool isEn) => isEn ? TitleEn : TitleVi;
    public string GetStatus(bool isEn) => isEn && !string.IsNullOrWhiteSpace(StatusTextEn) ? StatusTextEn! : StatusTextVi;
    public string GetGuidance(bool isEn) => isEn && !string.IsNullOrWhiteSpace(GuidanceEn) ? GuidanceEn! : GuidanceVi;
}

public sealed record AudioHealthReport(
    DateTimeOffset EvaluatedAtUtc,
    IReadOnlyList<HealthCheckItem> Items)
{
    public bool HasErrors => Items.Any(i => i.Severity == HealthSeverity.ActionRequired);
    public bool HasWarnings => Items.Any(i => i.Severity == HealthSeverity.Warning);
}

/// <summary>
/// Builds truthful, bilingual audio route & signal diagnostics from real engine state (F-V11, V18, docs/12_MVP_REFINEMENT.md).
/// Includes Bluetooth high-latency warnings (docs/06_QA.md) and never claims Discord/Meet received voice from render meter alone.
/// </summary>
public static class AudioHealthCheckService
{
    public static AudioHealthReport Evaluate(
        AppSettings settings,
        IReadOnlyList<AudioDeviceInfo> captureDevices,
        IReadOnlyList<AudioDeviceInfo> renderDevices,
        EngineState engineState,
        AudioErrorCode lastError,
        MeterSnapshot meter,
        AudioFormatInfo? negotiatedInputFormat,
        bool isEn = false)
    {
        var items = new List<HealthCheckItem>(5);

        // 1. Microphone, Permission & Bluetooth Check
        var micDev = captureDevices.FirstOrDefault(d =>
            string.Equals(d.EndpointId, settings.InputEndpointId, StringComparison.Ordinal));

        if (lastError == AudioErrorCode.MicDenied)
        {
            items.Add(MakeItem(
                "mic", isEn,
                "Microphone & Quyền truy cập", "Microphone & Permission",
                HealthSeverity.ActionRequired,
                "Bị chặn quyền Microphone", "Microphone permission denied",
                "Mở Windows Settings -> Privacy & Security -> Microphone và cấp quyền cho ứng dụng desktop.",
                "Open Windows Settings -> Privacy & Security -> Microphone and allow desktop apps."));
        }
        else if (micDev is null || !micDev.IsAvailable)
        {
            items.Add(MakeItem(
                "mic", isEn,
                "Microphone & Quyền truy cập", "Microphone & Permission",
                HealthSeverity.ActionRequired,
                "Chưa chọn hoặc không thấy Mic", "No valid Microphone selected",
                "Hãy cắm Microphone và chọn đúng thiết bị ở thanh Input phía trên.",
                "Connect a Microphone and select it in the top Input selector."));
        }
        else if (micDev.IsLikelyBluetooth || RoutingValidator.IsLikelyBluetoothName(micDev.FriendlyName))
        {
            items.Add(MakeItem(
                "mic", isEn,
                "Microphone & Quyền truy cập", "Microphone & Permission",
                HealthSeverity.Warning,
                $"Mic Bluetooth độ trễ cao: {micDev.FriendlyName}", $"High-latency Bluetooth Mic: {micDev.FriendlyName}",
                "Chế độ Bluetooth Hands-Free thường trễ 120–250 ms và giảm băng thông âm thanh. Khuyến nghị dùng Mic có dây/USB cho Karaoke & Live.",
                "Bluetooth Hands-Free profiles add 120–250 ms latency and narrow bandwidth. Wired/USB mics are recommended."));
        }
        else
        {
            var fmtVi = (negotiatedInputFormat ?? micDev.NativeFormat)?.ToString() ?? "Sẵn sàng";
            var fmtEn = (negotiatedInputFormat ?? micDev.NativeFormat)?.ToString() ?? "Ready";
            items.Add(MakeItem(
                "mic", isEn,
                "Microphone & Quyền truy cập", "Microphone & Permission",
                HealthSeverity.Ok,
                $"{micDev.FriendlyName} ({fmtVi})", $"{micDev.FriendlyName} ({fmtEn})",
                "Thiết bị đầu vào hợp lệ. Mic chỉ mở khi bạn chủ động bấm Live hoặc Quick Check.",
                "Valid capture endpoint. Microphone stays closed until you explicitly start Live or Quick Check."));
        }

        // 2. Signal Level & Clipping Protection
        if (meter.ClipCount > 20)
        {
            items.Add(MakeItem(
                "clip", isEn,
                "Mức âm lượng & Chống vỡ tiếng", "Level & Clipping Guard",
                HealthSeverity.Warning,
                $"Chạm ngưỡng Limiter ({meter.ClipCount} mẫu)", $"Limiter engaged ({meter.ClipCount} peaks)",
                "Bộ giới hạn mềm -1 dBFS đã bảo vệ tai nghe không bị chói, nhưng bạn nên giảm Input Gain 2–4 dB để tiếng tự nhiên hơn.",
                "The -1 dBFS smooth limiter protected your ears, but lowering Input Gain by 2–4 dB will improve dynamic headroom."));
        }
        else
        {
            var levelVi = engineState == EngineState.Live
                ? $"In {meter.InputPeakDbfs:F0} dBFS · Out {meter.OutputPeakDbfs:F0} dBFS · Limiter -1 dBFS bật"
                : "Smooth Limiter -1 dBFS & De-Esser sẵn sàng";
            var levelEn = engineState == EngineState.Live
                ? $"In {meter.InputPeakDbfs:F0} dBFS · Out {meter.OutputPeakDbfs:F0} dBFS · -1 dBFS Limiter active"
                : "Smooth -1 dBFS Limiter & De-Esser active";
            items.Add(MakeItem(
                "clip", isEn,
                "Mức âm lượng & Chống vỡ tiếng", "Level & Clipping Guard",
                HealthSeverity.Ok,
                levelVi, levelEn,
                "Chuỗi DSP tự động khử xung đột biến, giảm chói âm gió và giữ đỉnh mẫu an toàn ở -1 dBFS.",
                "DSP chain sanitizes spikes, tames harsh sibilance, and enforces a strict -1 dBFS safety ceiling."));
        }

        // 3. Monitor Headphone, Speaker Feedback & Bluetooth Latency Check
        var monDev = renderDevices.FirstOrDefault(d =>
            string.Equals(d.EndpointId, settings.MonitorEndpointId, StringComparison.Ordinal));

        if (!settings.MonitorEnabled)
        {
            items.Add(MakeItem(
                "monitor", isEn,
                "Nghe thử Tai nghe (Monitor)", "Headphone Monitor",
                HealthSeverity.Ok,
                "Đang TẮT (An toàn chống hú loa)", "OFF (Safe against speaker feedback)",
                "Chỉ bật Monitor khi đã đeo tai nghe có dây để nghe giọng mình theo thời gian thực.",
                "Enable Monitor only while wearing wired headphones to avoid acoustic feedback."));
        }
        else if (monDev is null || !monDev.IsAvailable)
        {
            items.Add(MakeItem(
                "monitor", isEn,
                "Nghe thử Tai nghe (Monitor)", "Headphone Monitor",
                HealthSeverity.ActionRequired,
                "Đã bật Monitor nhưng thiếu thiết bị đầu ra", "Monitor ON without valid output device",
                "Hãy chọn tai nghe ở mục Monitor hoặc tắt Monitor.",
                "Select a valid headphone endpoint or turn Monitor off."));
        }
        else if (monDev.IsLikelySpeaker || RoutingValidator.IsLikelySpeakerName(monDev.FriendlyName))
        {
            items.Add(MakeItem(
                "monitor", isEn,
                "Nghe thử Tai nghe (Monitor)", "Headphone Monitor",
                HealthSeverity.Warning,
                $"Cảnh báo hú âm: {monDev.FriendlyName}", $"Feedback risk: {monDev.FriendlyName}",
                "Bạn đang bật Monitor ra loa ngoài — tiếng loa dội lại vào Mic có thể gây tiếng hú lớn! Hãy chuyển sang tai nghe.",
                "Monitoring through speakers can cause loud acoustic feedback into your mic. Switch to headphones."));
        }
        else if (monDev.IsLikelyBluetooth || RoutingValidator.IsLikelyBluetoothName(monDev.FriendlyName))
        {
            items.Add(MakeItem(
                "monitor", isEn,
                "Nghe thử Tai nghe (Monitor)", "Headphone Monitor",
                HealthSeverity.Warning,
                $"Tai nghe Bluetooth trễ cao: {monDev.FriendlyName}", $"Bluetooth latency notice: {monDev.FriendlyName}",
                "Tai nghe Bluetooth thường trễ 100–220 ms khiến nghe giọng mình hơi vang chậm. Tai nghe có dây cho trải nghiệm tốt nhất.",
                "Bluetooth headphones typically add 100–220 ms delay during live monitoring. Wired headphones are recommended."));
        }
        else
        {
            items.Add(MakeItem(
                "monitor", isEn,
                "Nghe thử Tai nghe (Monitor)", "Headphone Monitor",
                HealthSeverity.Ok,
                $"Đang bật qua {monDev.FriendlyName}", $"Active on {monDev.FriendlyName}",
                "Âm lượng Monitor độc lập, không làm thay đổi thiết bị mặc định của Windows.",
                "Independent Monitor volume; Windows default audio devices remain untouched."));
        }

        // 4. Virtual Cable & Discord/Meet Route Check
        var cableDiag = VirtualCableAdvisor.Inspect(captureDevices, renderDevices);
        if (!cableDiag.IsVirtualCableDetected)
        {
            items.Add(MakeItem(
                "cable", isEn,
                "Đường Virtual Mic (Discord / Meet)", "Virtual Audio Cable Route",
                settings.VirtualRouteEnabled ? HealthSeverity.ActionRequired : HealthSeverity.Warning,
                "Chưa cài Virtual Audio Cable trên máy", "No external Virtual Audio Cable installed",
                "Chế độ thu âm/Karaoke nội bộ vẫn chạy 100%. Nếu muốn dùng trong Discord/Meet, xem hướng dẫn cài VB-CABLE bên cạnh.",
                "Local recording, Karaoke, Soundboard, and Quick Check work 100%. Install VB-CABLE only if routing to Discord/Meet."));
        }
        else if (!settings.VirtualRouteEnabled)
        {
            items.Add(MakeItem(
                "cable", isEn,
                "Đường Virtual Mic (Discord / Meet)", "Virtual Audio Cable Route",
                HealthSeverity.Ok,
                $"Sẵn sàng ({cableDiag.RecommendedRenderEndpoint?.FriendlyName}) — Đang TẮT",
                $"Detected ({cableDiag.RecommendedRenderEndpoint?.FriendlyName}) — Currently OFF",
                "Bật 'Đưa giọng qua Virtual Mic' và chọn CABLE Output làm Mic trong Discord/Meet khi cần gọi thoại.",
                "Enable 'Route to Virtual Mic' and select CABLE Output as your Microphone in Discord/Meet when needed."));
        }
        else
        {
            var routeCheck = RoutingValidator.ValidateLiveRoutes(settings, captureDevices, renderDevices);
            if (!routeCheck.IsValid && routeCheck.ErrorCode == AudioErrorCode.RouteLoop)
            {
                items.Add(MakeItem(
                    "cable", isEn,
                    "Đường Virtual Mic (Discord / Meet)", "Virtual Audio Cable Route",
                    HealthSeverity.ActionRequired,
                    "Lỗi cấu hình vòng lặp (Feedback Loop)", "Feedback Route Loop Blocked",
                    routeCheck.Message, "Input and output cannot share the same Virtual Cable loopback pair."));
            }
            else
            {
                items.Add(MakeItem(
                    "cable", isEn,
                    "Đường Virtual Mic (Discord / Meet)", "Virtual Audio Cable Route",
                    HealthSeverity.Ok,
                    "Đang phát sang Virtual Cable Render", "Streaming to Virtual Cable Render",
                    "Dùng nút 'Kiểm tra thu thử CABLE Output (5s)' bên dưới hoặc kiểm tra thanh Mic trong Discord/Meet để xác nhận.",
                    "Use the 'Probe CABLE Output (5s)' button below or check Discord/Meet's input meter to confirm reception."));
            }
        }

        // 5. Buffer, Clock Drift & Quality Mode Check
        var isSafe = string.Equals(settings.Quality, "safe", StringComparison.OrdinalIgnoreCase);
        if (meter.UnderrunCount > 15 || meter.OverrunCount > 15)
        {
            items.Add(MakeItem(
                "perf", isEn,
                "Độ ổn định Buffer & CPU", "Buffer & CPU Stability",
                HealthSeverity.Warning,
                $"Phát hiện trễ nhịp (Underrun: {meter.UnderrunCount}, Overrun: {meter.OverrunCount})",
                $"Buffer glitches detected (Underrun: {meter.UnderrunCount}, Overrun: {meter.OverrunCount})",
                isSafe
                    ? "Đang ở chế độ Safe (512 mẫu). Hãy đóng bớt ứng dụng nặng nền nếu tiếng bị ngắt quãng."
                    : "Nếu máy yếu bị khựng âm thanh khi chạy cùng game/trình duyệt, hãy chuyển Chất lượng sang 'Safe (Ổn định)' trong Cài đặt.",
                isSafe
                    ? "Already in Safe (512-sample) mode. Close heavy background apps if audio dropouts persist."
                    : "Switch Quality Mode to 'safe' in Settings for extra buffer headroom on low-spec laptops."));
        }
        else
        {
            var modeVi = isSafe ? "Safe (Buffer 512 — ưu tiên máy yếu)" : "Balanced (Buffer 256 — độ trễ thấp)";
            var modeEn = isSafe ? "Safe (512 frames — low-spec friendly)" : "Balanced (256 frames — low latency)";
            var latVi = engineState == EngineState.Live && meter.LatencyMs > 0 ? $" · Ước tính {meter.LatencyMs:F0} ms" : string.Empty;
            var latEn = engineState == EngineState.Live && meter.LatencyMs > 0 ? $" · Est. {meter.LatencyMs:F0} ms" : string.Empty;
            items.Add(MakeItem(
                "perf", isEn,
                "Độ ổn định Buffer & CPU", "Buffer & CPU Stability",
                HealthSeverity.Ok,
                $"{modeVi}{latVi}", $"{modeEn}{latEn}",
                "Bộ bù lệch xung nhịp tự động (±0.5%) và hàng đợi giới hạn 0-byte-alloc đang hoạt động ổn định.",
                "Zero-allocation bounded queues and ±0.5% PI clock-drift compensation are operating normally."));
        }

        return new AudioHealthReport(DateTimeOffset.UtcNow, items);
    }

    private static HealthCheckItem MakeItem(
        string id,
        bool isEn,
        string titleVi,
        string titleEn,
        HealthSeverity severity,
        string statusVi,
        string statusEn,
        string guidanceVi,
        string guidanceEn) =>
        new(
            Id: id,
            TitleVi: isEn ? titleEn : titleVi,
            TitleEn: titleEn,
            Severity: severity,
            StatusTextVi: isEn ? statusEn : statusVi,
            GuidanceVi: isEn ? guidanceEn : guidanceVi,
            StatusTextEn: statusEn,
            GuidanceEn: guidanceEn);
}
