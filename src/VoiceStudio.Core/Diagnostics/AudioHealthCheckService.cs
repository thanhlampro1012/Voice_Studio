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
                "Mic", "Microphone",
                HealthSeverity.ActionRequired,
                "Windows đang chặn mic", "Windows is blocking the microphone",
                "Mở Cài đặt Windows, vào Quyền riêng tư và bảo mật, chọn Micrô, rồi cho phép ứng dụng máy tính dùng mic.",
                "Open Windows Settings, go to Privacy and security, choose Microphone, then allow desktop apps."));
        }
        else if (micDev is null || !micDev.IsAvailable)
        {
            items.Add(MakeItem(
                "mic", isEn,
                "Mic", "Microphone",
                HealthSeverity.ActionRequired,
                "Không thấy mic nào", "No microphone found",
                "Cắm mic vào máy rồi chọn nó ở cuối cửa sổ.",
                "Plug one in, then pick it at the bottom of the window."));
        }
        else if (micDev.IsLikelyBluetooth || RoutingValidator.IsLikelyBluetoothName(micDev.FriendlyName))
        {
            items.Add(MakeItem(
                "mic", isEn,
                "Mic", "Microphone",
                HealthSeverity.Warning,
                $"{micDev.FriendlyName} nối qua Bluetooth", $"{micDev.FriendlyName} is on Bluetooth",
                "Mic Bluetooth nghe trễ và kém rõ hơn. Khi hát hoặc nói trực tiếp nên dùng mic có dây.",
                "Hands-Free Bluetooth sounds late and less clear. Use a wired mic for singing or live talk."));
        }
        else
        {
            items.Add(MakeItem(
                "mic", isEn,
                "Mic", "Microphone",
                HealthSeverity.Ok,
                micDev.FriendlyName, micDev.FriendlyName,
                "Mic chỉ mở khi bạn bấm Bật mic hoặc Thử 10 giây.",
                "The mic only opens when you press Turn mic on or Try 10 seconds."));
        }

        // 2. Signal Level & Clipping Protection
        if (meter.ClipCount > 20)
        {
            items.Add(MakeItem(
                "clip", isEn,
                "Độ to", "Loudness",
                HealthSeverity.Warning,
                $"Nói hơi to, đã chặn {meter.ClipCount} lần", $"A bit loud, held back {meter.ClipCount} times",
                "Kéo thanh Độ to xuống 2 tới 4 dB, tiếng sẽ tự nhiên hơn.",
                "Lower Loudness by 2 to 4 dB for a more natural sound."));
        }
        else
        {
            var levelVi = engineState == EngineState.Live
                ? $"Vào {meter.InputPeakDbfs:F0} dB, ra {meter.OutputPeakDbfs:F0} dB"
                : "Ổn";
            var levelEn = engineState == EngineState.Live
                ? $"In {meter.InputPeakDbfs:F0} dB, out {meter.OutputPeakDbfs:F0} dB"
                : "Fine";
            items.Add(MakeItem(
                "clip", isEn,
                "Độ to", "Loudness",
                HealthSeverity.Ok,
                levelVi, levelEn,
                "Tiếng to quá sẽ tự được ghìm lại, không làm đau tai người nghe.",
                "Anything too loud is held back so nobody gets hurt ears."));
        }

        // 3. Monitor Headphone, Speaker Feedback & Bluetooth Latency Check
        var monDev = renderDevices.FirstOrDefault(d =>
            string.Equals(d.EndpointId, settings.MonitorEndpointId, StringComparison.Ordinal));

        if (!settings.MonitorEnabled)
        {
            items.Add(MakeItem(
                "monitor", isEn,
                "Tai nghe", "Headphones",
                HealthSeverity.Ok,
                "Chưa nghe giọng mình", "Not listening to yourself",
                "Đeo tai nghe có dây rồi hãy bật Nghe giọng mình.",
                "Put on wired headphones before turning on Hear myself."));
        }
        else if (monDev is null || !monDev.IsAvailable)
        {
            items.Add(MakeItem(
                "monitor", isEn,
                "Tai nghe", "Headphones",
                HealthSeverity.ActionRequired,
                "Không thấy tai nghe đã chọn", "The chosen headphones are missing",
                "Chọn lại tai nghe ở cuối cửa sổ, hoặc tắt Nghe giọng mình.",
                "Pick your headphones again at the bottom, or turn off Hear myself."));
        }
        else if (monDev.IsLikelySpeaker || RoutingValidator.IsLikelySpeakerName(monDev.FriendlyName))
        {
            items.Add(MakeItem(
                "monitor", isEn,
                "Tai nghe", "Headphones",
                HealthSeverity.Warning,
                $"Đang phát ra loa: {monDev.FriendlyName}", $"Playing on speakers: {monDev.FriendlyName}",
                "Tiếng từ loa lọt lại vào mic sẽ hú lên rất to. Chuyển sang tai nghe nhé.",
                "Speaker sound leaking into the mic will howl. Switch to headphones."));
        }
        else if (monDev.IsLikelyBluetooth || RoutingValidator.IsLikelyBluetoothName(monDev.FriendlyName))
        {
            items.Add(MakeItem(
                "monitor", isEn,
                "Tai nghe", "Headphones",
                HealthSeverity.Warning,
                $"{monDev.FriendlyName} nối qua Bluetooth", $"{monDev.FriendlyName} is on Bluetooth",
                "Bạn sẽ nghe giọng mình chậm một nhịp. Tai nghe có dây thì không bị.",
                "You will hear yourself a beat late. Wired headphones avoid that."));
        }
        else
        {
            items.Add(MakeItem(
                "monitor", isEn,
                "Tai nghe", "Headphones",
                HealthSeverity.Ok,
                $"Đang nghe qua {monDev.FriendlyName}", $"Listening on {monDev.FriendlyName}",
                "Chỉnh to nhỏ ở đây không ảnh hưởng âm lượng của Windows.",
                "Volume here does not change your Windows volume."));
        }

        // 4. Virtual Cable & Discord/Meet Route Check
        var cableDiag = VirtualCableAdvisor.Inspect(captureDevices, renderDevices);
        if (!cableDiag.IsVirtualCableDetected)
        {
            items.Add(MakeItem(
                "cable", isEn,
                "Gọi nhóm", "Group calls",
                settings.VirtualRouteEnabled ? HealthSeverity.ActionRequired : HealthSeverity.Warning,
                "Chưa có dây cáp ảo", "No virtual cable yet",
                "Chỉ cần khi muốn dùng giọng đã đổi trong Discord hay Meet. Thu âm và hát không cần.",
                "Only needed for using your changed voice in Discord or Meet. Recording and singing work without it."));
        }
        else if (!settings.VirtualRouteEnabled)
        {
            items.Add(MakeItem(
                "cable", isEn,
                "Gọi nhóm", "Group calls",
                HealthSeverity.Ok,
                $"Đã có {cableDiag.RecommendedRenderEndpoint?.FriendlyName}, đang tắt",
                $"Found {cableDiag.RecommendedRenderEndpoint?.FriendlyName}, turned off",
                "Khi cần gọi, bật Gửi giọng vào cuộc gọi trong mục Gọi nhóm.",
                "Turn on Send my voice to the call when you need it."));
        }
        else
        {
            var routeCheck = RoutingValidator.ValidateLiveRoutes(settings, captureDevices, renderDevices);
            if (!routeCheck.IsValid && routeCheck.ErrorCode == AudioErrorCode.RouteLoop)
            {
                items.Add(MakeItem(
                    "cable", isEn,
                    "Gọi nhóm", "Group calls",
                    HealthSeverity.ActionRequired,
                    "Tiếng đang chạy vòng tròn", "The sound is going in a circle",
                    routeCheck.Message, "The mic and the output cannot be the same virtual cable."));
            }
            else
            {
                items.Add(MakeItem(
                    "cable", isEn,
                    "Gọi nhóm", "Group calls",
                    HealthSeverity.Ok,
                    "Đang gửi giọng vào dây cáp ảo", "Sending your voice to the virtual cable",
                    "Bấm Kiểm tra dây cáp trong mục Gọi nhóm để chắc là tiếng đã tới nơi.",
                    "Press Test the cable to be sure the sound arrives."));
            }
        }

        // 5. Buffer, Clock Drift & Quality Mode Check
        var isSafe = string.Equals(settings.Quality, "safe", StringComparison.OrdinalIgnoreCase);
        if (meter.UnderrunCount > 15 || meter.OverrunCount > 15)
        {
            items.Add(MakeItem(
                "perf", isEn,
                "Máy theo kịp không", "Is the computer keeping up",
                HealthSeverity.Warning,
                $"Bị khựng {meter.UnderrunCount + meter.OverrunCount} lần",
                $"Stuttered {meter.UnderrunCount + meter.OverrunCount} times",
                isSafe
                    ? "Đang ở chế độ chắc chắn rồi. Đóng bớt ứng dụng nặng nếu tiếng vẫn ngắt quãng."
                    : "Vào Cài đặt, chuyển Cách xử lý sang Chắc chắn.",
                isSafe
                    ? "Already on the steady setting. Close heavy apps if it still stutters."
                    : "In Settings, switch Processing to Steady."));
        }
        else
        {
            var modeVi = isSafe ? "Kịp, đang ưu tiên chắc chắn" : "Kịp, đang ưu tiên nhanh";
            var modeEn = isSafe ? "Yes, on the steady setting" : "Yes, on the fast setting";
            var latVi = engineState == EngineState.Live && meter.LatencyMs > 0 ? $", tiếng ra sau {meter.LatencyMs:F0} phần nghìn giây" : string.Empty;
            var latEn = engineState == EngineState.Live && meter.LatencyMs > 0 ? $", {meter.LatencyMs:F0} ms behind" : string.Empty;
            items.Add(MakeItem(
                "perf", isEn,
                "Máy theo kịp không", "Is the computer keeping up",
                HealthSeverity.Ok,
                $"{modeVi}{latVi}", $"{modeEn}{latEn}",
                "Không bị khựng lần nào đáng kể.",
                "No stutters worth mentioning."));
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
