using VoiceStudio.Core.Contracts;

namespace VoiceStudio.Core.Routing;

public sealed record VirtualCableDiagnostics(
    bool IsVirtualCableDetected,
    AudioDeviceInfo? RecommendedRenderEndpoint,
    AudioDeviceInfo? MatchingCaptureEndpoint,
    string StatusSummaryVi,
    IReadOnlyList<string> SetupStepsVi,
    string OfficialVendorUrl);

/// <summary>
/// Non-intrusive Virtual Audio Cable detector & step-by-step Discord/Meet setup guide (F-V04, V09, V-07).
/// Never installs drivers, never modifies Windows default devices, and keeps local mode 100% functional without a cable.
/// </summary>
public static class VirtualCableAdvisor
{
    public const string VbCableOfficialUrl = "https://vb-audio.com/Cable/";

    public static VirtualCableDiagnostics Inspect(
        IReadOnlyList<AudioDeviceInfo> captureDevices,
        IReadOnlyList<AudioDeviceInfo> renderDevices)
    {
        var cableRenders = renderDevices
            .Where(d => d.IsAvailable && (d.IsLikelyVirtualCable || RoutingValidator.IsLikelyVirtualCableName(d.FriendlyName)))
            .OrderByDescending(d => d.FriendlyName.Contains("CABLE Input", StringComparison.OrdinalIgnoreCase))
            .ThenBy(d => d.FriendlyName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var recommendedRender = cableRenders.FirstOrDefault();

        AudioDeviceInfo? matchingCapture = null;
        if (recommendedRender is not null)
        {
            matchingCapture = captureDevices.FirstOrDefault(c =>
                c.IsAvailable && RoutingValidator.IsSameVirtualCablePair(c.FriendlyName, recommendedRender.FriendlyName))
                ?? captureDevices.FirstOrDefault(c =>
                    c.IsAvailable && (c.IsLikelyVirtualCable || RoutingValidator.IsLikelyVirtualCableName(c.FriendlyName)));
        }

        if (recommendedRender is not null)
        {
            var captureLabel = matchingCapture?.FriendlyName ?? "CABLE Output (VB-Audio Virtual Cable)";
            return new VirtualCableDiagnostics(
                IsVirtualCableDetected: true,
                RecommendedRenderEndpoint: recommendedRender,
                MatchingCaptureEndpoint: matchingCapture,
                StatusSummaryVi: $"Đã phát hiện thiết bị cáp âm thanh ảo: {recommendedRender.FriendlyName}",
                SetupStepsVi:
                [
                    $"1. Trong Voice Studio -> bật 'Đưa giọng qua Virtual Mic' và chọn đầu ra '{recommendedRender.FriendlyName}'.",
                    $"2. Mở Discord / Google Meet / Zoom -> Cài đặt Âm thanh -> chọn Microphone đầu vào là '{captureLabel}'.",
                    "3. Không đổi thiết bị Loa/Mic mặc định của Windows để tránh vọng tiếng hệ thống vào cuộc gọi.",
                    "4. Bấm 'Bắt đầu Live' trong Voice Studio rồi thử thanh kiểm tra mic trong Discord/Meet."
                ],
                OfficialVendorUrl: VbCableOfficialUrl);
        }

        return new VirtualCableDiagnostics(
            IsVirtualCableDetected: false,
            RecommendedRenderEndpoint: null,
            MatchingCaptureEndpoint: null,
            StatusSummaryVi: "Chưa cài Virtual Audio Cable — Chế độ thu âm, Karaoke, Soundboard và nghe thử A/B trên máy vẫn hoạt động đầy đủ.",
            SetupStepsVi:
            [
                $"1. Nếu muốn đưa giọng đã chỉnh vào Discord / Google Meet, tải driver có chữ ký số từ trang chính thức: {VbCableOfficialUrl}",
                "2. Giải nén và cài đặt theo hướng dẫn của nhà cung cấp (khởi động lại Windows nếu được yêu cầu).",
                "3. Mở lại Voice Studio -> bấm 'Làm mới thiết bị', chọn đầu ra 'CABLE Input' và chọn Mic 'CABLE Output' trong Discord/Meet."
            ],
            OfficialVendorUrl: VbCableOfficialUrl);
    }
}
