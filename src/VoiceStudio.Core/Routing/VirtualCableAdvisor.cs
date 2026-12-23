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
                StatusSummaryVi: $"Đã thấy dây cáp ảo: {recommendedRender.FriendlyName}",
                SetupStepsVi:
                [
                    "Bật công tắc Gửi giọng vào cuộc gọi ở trên.",
                    $"Trong Discord, Meet hay Zoom, vào phần âm thanh và chọn mic là {captureLabel}.",
                    "Để nguyên loa và mic mặc định của Windows.",
                    "Bấm Bật mic rồi nói thử."
                ],
                OfficialVendorUrl: VbCableOfficialUrl);
        }

        return new VirtualCableDiagnostics(
            IsVirtualCableDetected: false,
            RecommendedRenderEndpoint: null,
            MatchingCaptureEndpoint: null,
            StatusSummaryVi: "Máy này chưa có dây cáp ảo.",
            SetupStepsVi:
            [
                "Tải VB-CABLE miễn phí từ trang của nhà làm ra nó. Đây là phần mềm riêng, không đi kèm Voice Studio.",
                "Giải nén, cài đặt, rồi khởi động lại máy nếu được hỏi.",
                "Mở lại Voice Studio và quay lại trang này, phần còn lại sẽ tự hiện ra."
            ],
            OfficialVendorUrl: VbCableOfficialUrl);
    }
}
