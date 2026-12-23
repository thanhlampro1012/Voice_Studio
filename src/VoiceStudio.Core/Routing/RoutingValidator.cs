using VoiceStudio.Core.Contracts;

namespace VoiceStudio.Core.Routing;

/// <summary>
/// Pure domain validator for input/monitor/virtual-cable routing rules (V-01, V-07, V-08).
/// Prevents feedback loops, duplicate output endpoints, and missing devices.
/// </summary>
public static class RoutingValidator
{
    private static readonly string[] VirtualCableKeywords =
    [
        "cable", "vb-audio", "virtual audio", "voicemeeter", "vac ", "virtual mic", "steam streaming microphone"
    ];

    private static readonly string[] HeadphoneKeywords =
    [
        "headphone", "headset", "earphone", "earbud", "tai nghe", "buds", "airpods"
    ];

    private static readonly string[] SpeakerKeywords =
    [
        "speaker", "loa", "hdmi", "displayport", "monitor audio"
    ];

    private static readonly string[] BluetoothKeywords =
    [
        "bluetooth", "hands-free", "hf audio", "airpods", "galaxy buds", "wh-1000", "wf-1000", "le audio", "a2dp", "bthhfenum"
    ];

    public static bool IsLikelyBluetoothName(string? friendlyName)
    {
        if (string.IsNullOrWhiteSpace(friendlyName))
        {
            return false;
        }

        foreach (var kw in BluetoothKeywords)
        {
            if (friendlyName.Contains(kw, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsLikelyVirtualCableName(string? friendlyName)
    {
        if (string.IsNullOrWhiteSpace(friendlyName))
        {
            return false;
        }

        foreach (var kw in VirtualCableKeywords)
        {
            if (friendlyName.Contains(kw, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsLikelySpeakerName(string? friendlyName)
    {
        if (string.IsNullOrWhiteSpace(friendlyName) || IsLikelyVirtualCableName(friendlyName))
        {
            return false;
        }

        foreach (var hp in HeadphoneKeywords)
        {
            if (friendlyName.Contains(hp, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        foreach (var sp in SpeakerKeywords)
        {
            if (friendlyName.Contains(sp, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static RouteValidationResult ValidateLiveRoutes(
        AppSettings settings,
        IReadOnlyList<AudioDeviceInfo> captureDevices,
        IReadOnlyList<AudioDeviceInfo> renderDevices)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (string.IsNullOrWhiteSpace(settings.InputEndpointId))
        {
            return new RouteValidationResult(
                false,
                AudioErrorCode.DeviceMissing,
                "Chưa chọn mic. Chọn một mic ở cuối cửa sổ trước đã.");
        }

        var inputDevice = captureDevices.FirstOrDefault(d =>
            string.Equals(d.EndpointId, settings.InputEndpointId, StringComparison.Ordinal));
        if (inputDevice is null || !inputDevice.IsAvailable || inputDevice.Flow != AudioDeviceFlow.Capture)
        {
            return new RouteValidationResult(
                false,
                AudioErrorCode.DeviceMissing,
                "Không thấy mic đã chọn. Kiểm tra lại dây cắm rồi thử lại.");
        }

        AudioDeviceInfo? monitorDevice = null;
        if (settings.MonitorEnabled)
        {
            if (string.IsNullOrWhiteSpace(settings.MonitorEndpointId))
            {
                return new RouteValidationResult(
                    false,
                    AudioErrorCode.DeviceMissing,
                    "Chưa chọn tai nghe để nghe giọng mình.");
            }

            monitorDevice = renderDevices.FirstOrDefault(d =>
                string.Equals(d.EndpointId, settings.MonitorEndpointId, StringComparison.Ordinal));
            if (monitorDevice is null || !monitorDevice.IsAvailable || monitorDevice.Flow != AudioDeviceFlow.Render)
            {
                return new RouteValidationResult(
                    false,
                    AudioErrorCode.DeviceMissing,
                    "Không thấy tai nghe đã chọn.");
            }
        }

        AudioDeviceInfo? cableDevice = null;
        var hasAnyVirtualCable = renderDevices.Any(d => d.IsAvailable && (d.IsLikelyVirtualCable || IsLikelyVirtualCableName(d.FriendlyName)));

        if (settings.VirtualRouteEnabled)
        {
            if (string.IsNullOrWhiteSpace(settings.VirtualRenderEndpointId))
            {
                return new RouteValidationResult(
                    false,
                    AudioErrorCode.DeviceMissing,
                    "Chưa chọn dây cáp ảo để gửi giọng vào cuộc gọi.",
                    HasMissingVirtualCableWarning: !hasAnyVirtualCable);
            }

            cableDevice = renderDevices.FirstOrDefault(d =>
                string.Equals(d.EndpointId, settings.VirtualRenderEndpointId, StringComparison.Ordinal));
            if (cableDevice is null || !cableDevice.IsAvailable || cableDevice.Flow != AudioDeviceFlow.Render)
            {
                return new RouteValidationResult(
                    false,
                    AudioErrorCode.DeviceMissing,
                    "Không thấy dây cáp ảo đã chọn.",
                    HasMissingVirtualCableWarning: !hasAnyVirtualCable);
            }
        }

        // Reject duplicate render endpoint for Monitor and Virtual Cable (docs/03 & docs/08).
        if (monitorDevice is not null && cableDevice is not null &&
            string.Equals(monitorDevice.EndpointId, cableDevice.EndpointId, StringComparison.Ordinal))
        {
            return new RouteValidationResult(
                false,
                AudioErrorCode.RouteLoop,
                "Tai nghe và dây cáp ảo đang là cùng một thiết bị. Chọn hai cái khác nhau.");
        }

        // Reject virtual cable feedback loop (e.g. Input = CABLE Output and Monitor/Cable = CABLE Input of same cable).
        if (monitorDevice is not null && IsSameVirtualCablePair(inputDevice.FriendlyName, monitorDevice.FriendlyName))
        {
            return new RouteValidationResult(
                false,
                AudioErrorCode.RouteLoop,
                "Mic và tai nghe đang cùng nằm trên một dây cáp ảo, tiếng sẽ chạy vòng tròn. Chọn mic thật nhé.");
        }

        if (cableDevice is not null && IsSameVirtualCablePair(inputDevice.FriendlyName, cableDevice.FriendlyName))
        {
            return new RouteValidationResult(
                false,
                AudioErrorCode.RouteLoop,
                "Mic đang chọn chính là đầu kia của dây cáp ảo, tiếng sẽ chạy vòng tròn. Chọn mic thật nhé.");
        }

        // Also advise if Monitor is routed into a Virtual Cable (V-08: Monitor should be headphones, not a virtual cable).
        if (monitorDevice is not null && (monitorDevice.IsLikelyVirtualCable || IsLikelyVirtualCableName(monitorDevice.FriendlyName)))
        {
            return new RouteValidationResult(
                false,
                AudioErrorCode.RouteLoop,
                "Dây cáp ảo không phải tai nghe. Chọn tai nghe thật để nghe giọng mình.");
        }

        var speakerWarning = monitorDevice is not null &&
            (monitorDevice.IsLikelySpeaker || IsLikelySpeakerName(monitorDevice.FriendlyName));

        var bluetoothWarning =
            inputDevice.IsLikelyBluetooth || IsLikelyBluetoothName(inputDevice.FriendlyName) ||
            (monitorDevice is not null && (monitorDevice.IsLikelyBluetooth || IsLikelyBluetoothName(monitorDevice.FriendlyName)));

        return new RouteValidationResult(
            true,
            AudioErrorCode.None,
            "Đường tiếng ổn.",
            HasSpeakerFeedbackWarning: speakerWarning,
            HasMissingVirtualCableWarning: !hasAnyVirtualCable,
            HasBluetoothLatencyWarning: bluetoothWarning);
    }

    public static bool IsSameVirtualCablePair(string? captureName, string? renderName)
    {
        if (string.IsNullOrWhiteSpace(captureName) || string.IsNullOrWhiteSpace(renderName))
        {
            return false;
        }

        if (!IsLikelyVirtualCableName(captureName) || !IsLikelyVirtualCableName(renderName))
        {
            return false;
        }

        var normCapture = NormalizeCableStem(captureName);
        var normRender = NormalizeCableStem(renderName);
        return normCapture.Length >= 4 && string.Equals(normCapture, normRender, StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeCableStem(string name)
    {
        var s = name
            .Replace("Output", "", StringComparison.OrdinalIgnoreCase)
            .Replace("Input", "", StringComparison.OrdinalIgnoreCase)
            .Replace("Out", "", StringComparison.OrdinalIgnoreCase)
            .Replace("In", "", StringComparison.OrdinalIgnoreCase)
            .Trim();
        return s;
    }
}
