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
    string GuidanceVi);

public sealed record AudioHealthReport(
    DateTimeOffset EvaluatedAtUtc,
    IReadOnlyList<HealthCheckItem> Items)
{
    public bool HasErrors => Items.Any(i => i.Severity == HealthSeverity.ActionRequired);
    public bool HasWarnings => Items.Any(i => i.Severity == HealthSeverity.Warning);
}

/// <summary>
/// Builds truthful, actionable audio route & signal diagnostics from real engine state (F-V11, V18, docs/12_MVP_REFINEMENT.md).
/// Never claims Discord/Meet received voice from render meter alone.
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
        AudioFormatInfo? negotiatedInputFormat)
    {
        var items = new List<HealthCheckItem>(5);

        // 1. Microphone & Permission Check
        var micDev = captureDevices.FirstOrDefault(d =>
            string.Equals(d.EndpointId, settings.InputEndpointId, StringComparison.Ordinal));

        if (lastError == AudioErrorCode.MicDenied)
        {
            items.Add(new HealthCheckItem(
                "mic",
                "Microphone & Quyền truy cập",
                "Microphone & Permission",
                HealthSeverity.ActionRequired,
                "Bị chặn quyền Microphone",
                "Mở Windows Settings -> Privacy & Security -> Microphone và cấp quyền cho ứng dụng desktop."));
        }
        else if (micDev is null || !micDev.IsAvailable)
        {
            items.Add(new HealthCheckItem(
                "mic",
                "Microphone & Quyền truy cập",
                "Microphone & Permission",
                HealthSeverity.ActionRequired,
                "Chưa chọn hoặc không thấy Mic",
                "Hãy cắm Microphone và chọn đúng thiết bị ở thanh Input phía trên."));
        }
        else
        {
            var fmtText = (negotiatedInputFormat ?? micDev.NativeFormat)?.ToString() ?? "Sẵn sàng";
            items.Add(new HealthCheckItem(
                "mic",
                "Microphone & Quyền truy cập",
                "Microphone & Permission",
                HealthSeverity.Ok,
                $"{micDev.FriendlyName} ({fmtText})",
                "Thiết bị đầu vào hợp lệ. Mic chỉ mở khi bạn chủ động bấm Live hoặc Quick Check."));
        }

        // 2. Signal Level & Clipping Protection
        if (meter.ClipCount > 20)
        {
            items.Add(new HealthCheckItem(
                "clip",
                "Mức âm lượng & Chống vỡ tiếng",
                "Level & Clipping Guard",
                HealthSeverity.Warning,
                $"Chạm ngưỡng Limiter ({meter.ClipCount} mẫu)",
                "Bộ giới hạn -1 dBFS đã bảo vệ tai nghe không bị chói, nhưng bạn nên giảm Input Gain 2–4 dB để tiếng tự nhiên hơn."));
        }
        else
        {
            var levelNote = engineState == EngineState.Live
                ? $"In {meter.InputPeakDbfs:F0} dBFS · Out {meter.OutputPeakDbfs:F0} dBFS · Limiter -1 dBFS bật"
                : "Limiter bảo vệ -1 dBFS luôn bật (cả khi Bypass)";
            items.Add(new HealthCheckItem(
                "clip",
                "Mức âm lượng & Chống vỡ tiếng",
                "Level & Clipping Guard",
                HealthSeverity.Ok,
                levelNote,
                "Chuỗi DSP tự động khử xung đột biến và giữ đỉnh mẫu an toàn ở -1 dBFS."));
        }

        // 3. Monitor Headphone & Acoustic Feedback Check
        var monDev = renderDevices.FirstOrDefault(d =>
            string.Equals(d.EndpointId, settings.MonitorEndpointId, StringComparison.Ordinal));

        if (!settings.MonitorEnabled)
        {
            items.Add(new HealthCheckItem(
                "monitor",
                "Nghe thử Tai nghe (Monitor)",
                "Headphone Monitor",
                HealthSeverity.Ok,
                "Đang TẮT (An toàn chống hú loa)",
                "Chỉ bật Monitor khi đã đeo tai nghe có dây để nghe giọng mình theo thời gian thực."));
        }
        else if (monDev is null || !monDev.IsAvailable)
        {
            items.Add(new HealthCheckItem(
                "monitor",
                "Nghe thử Tai nghe (Monitor)",
                "Headphone Monitor",
                HealthSeverity.ActionRequired,
                "Đã bật Monitor nhưng thiếu thiết bị đầu ra",
                "Hãy chọn tai nghe ở mục Monitor hoặc tắt Monitor."));
        }
        else if (monDev.IsLikelySpeaker || RoutingValidator.IsLikelySpeakerName(monDev.FriendlyName))
        {
            items.Add(new HealthCheckItem(
                "monitor",
                "Nghe thử Tai nghe (Monitor)",
                "Headphone Monitor",
                HealthSeverity.Warning,
                $"Cảnh báo hú âm: {monDev.FriendlyName}",
                "Bạn đang bật Monitor ra loa ngoài — tiếng loa dội lại vào Mic có thể gây tiếng hú lớn! Hãy chuyển sang tai nghe."));
        }
        else
        {
            items.Add(new HealthCheckItem(
                "monitor",
                "Nghe thử Tai nghe (Monitor)",
                "Headphone Monitor",
                HealthSeverity.Ok,
                $"Đang bật qua {monDev.FriendlyName}",
                "Âm lượng Monitor độc lập, không làm thay đổi thiết bị mặc định của Windows."));
        }

        // 4. Virtual Cable & Discord/Meet Route Check
        var cableDiag = VirtualCableAdvisor.Inspect(captureDevices, renderDevices);
        if (!cableDiag.IsVirtualCableDetected)
        {
            items.Add(new HealthCheckItem(
                "cable",
                "Đường Virtual Mic (Discord / Meet)",
                "Virtual Audio Cable Route",
                settings.VirtualRouteEnabled ? HealthSeverity.ActionRequired : HealthSeverity.Warning,
                "Chưa cài Virtual Audio Cable trên máy",
                "Chế độ thu âm/Karaoke nội bộ vẫn chạy 100%. Nếu muốn dùng trong Discord/Meet, xem hướng dẫn cài VB-CABLE bên cạnh."));
        }
        else if (!settings.VirtualRouteEnabled)
        {
            items.Add(new HealthCheckItem(
                "cable",
                "Đường Virtual Mic (Discord / Meet)",
                "Virtual Audio Cable Route",
                HealthSeverity.Ok,
                $"Sẵn sàng ({cableDiag.RecommendedRenderEndpoint?.FriendlyName}) — Đang TẮT",
                "Bật 'Đưa giọng qua Virtual Mic' và chọn CABLE Output làm Mic trong Discord/Meet khi cần gọi thoại."));
        }
        else
        {
            var routeCheck = RoutingValidator.ValidateLiveRoutes(settings, captureDevices, renderDevices);
            if (!routeCheck.IsValid && routeCheck.ErrorCode == AudioErrorCode.RouteLoop)
            {
                items.Add(new HealthCheckItem(
                    "cable",
                    "Đường Virtual Mic (Discord / Meet)",
                    "Virtual Audio Cable Route",
                    HealthSeverity.ActionRequired,
                    "Lỗi cấu hình vòng lặp (Feedback Loop)",
                    routeCheck.Message));
            }
            else
            {
                items.Add(new HealthCheckItem(
                    "cable",
                    "Đường Virtual Mic (Discord / Meet)",
                    "Virtual Audio Cable Route",
                    HealthSeverity.Ok,
                    "Đang phát sang Virtual Cable Render",
                    "Lưu ý: Hãy mở Cài đặt Âm thanh trong Discord/Meet, chọn 'CABLE Output' và kiểm tra thanh mic bên đó nhận tín hiệu."));
            }
        }

        // 5. Buffer, Clock Drift & Quality Mode Check
        var isSafe = string.Equals(settings.Quality, "safe", StringComparison.OrdinalIgnoreCase);
        if (meter.UnderrunCount > 15 || meter.OverrunCount > 15)
        {
            items.Add(new HealthCheckItem(
                "perf",
                "Độ ổn định Buffer & CPU",
                "Buffer & CPU Stability",
                HealthSeverity.Warning,
                $"Phát hiện trễ nhịp (Underrun: {meter.UnderrunCount}, Overrun: {meter.OverrunCount})",
                isSafe
                    ? "Đang ở chế độ Safe (512 mẫu). Hãy đóng bớt ứng dụng nặng nền nếu tiếng bị ngắt quãng."
                    : "Nếu máy yếu bị khựng âm thanh khi chạy cùng game/trình duyệt, hãy chuyển Chất lượng sang 'Safe (Ổn định)' trong Cài đặt."));
        }
        else
        {
            var modeLabel = isSafe ? "Safe (Buffer 512 — ưu tiên máy yếu)" : "Balanced (Buffer 256 — độ trễ thấp)";
            var latText = engineState == EngineState.Live && meter.LatencyMs > 0
                ? $" · Ước tính {meter.LatencyMs:F0} ms"
                : string.Empty;
            items.Add(new HealthCheckItem(
                "perf",
                "Độ ổn định Buffer & CPU",
                "Buffer & CPU Stability",
                HealthSeverity.Ok,
                $"{modeLabel}{latText}",
                "Bộ bù lệch xung nhịp tự động (±0.5%) và hàng đợi giới hạn đang hoạt động bình thường."));
        }

        return new AudioHealthReport(DateTimeOffset.UtcNow, items);
    }
}
