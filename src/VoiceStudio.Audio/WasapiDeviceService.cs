using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Interfaces;
using VoiceStudio.Core.Routing;

namespace VoiceStudio.Audio;

/// <summary>
/// Enumerates and watches Windows WASAPI capture/render endpoints lazily.
/// Never touches hardware or opens audio streams until explicitly queried; dispatches notifications asynchronously
/// off CoreAudio's internal notification worker thread to prevent COM deadlocks.
/// </summary>
public sealed class WasapiDeviceService : IAudioDeviceService
{
    private readonly object _sync = new();
    private readonly IAppLogger? _logger;
    private MMDeviceEnumerator? _watchEnumerator;
    private MMDeviceNotificationClient? _notificationClient;
    private bool _disposed;

    public WasapiDeviceService(IAppLogger? logger = null)
    {
        _logger = logger;
    }

    public event EventHandler<DeviceChangeNotification>? DeviceChanged;

    public IReadOnlyList<AudioDeviceInfo> EnumerateDevices(AudioDeviceFlow flow) =>
        EnumerateDevicesCore(flow, probeMixFormat: false);

    public IReadOnlyList<AudioDeviceInfo> EnumerateDevicesWithFormats(AudioDeviceFlow flow) =>
        EnumerateDevicesCore(flow, probeMixFormat: true);

    private IReadOnlyList<AudioDeviceInfo> EnumerateDevicesCore(AudioDeviceFlow flow, bool probeMixFormat)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var dataFlow = flow == AudioDeviceFlow.Capture ? DataFlow.Capture : DataFlow.Render;
        var results = new List<AudioDeviceInfo>();

        try
        {
            using var enumerator = new MMDeviceEnumerator();
            string? defaultId = null;
            if (enumerator.TryGetDefaultAudioEndpoint(dataFlow, Role.Multimedia, out var defaultDev) && defaultDev is not null)
            {
                using (defaultDev)
                {
                    defaultId = defaultDev.ID;
                }
            }

            var endpoints = enumerator.EnumerateAudioEndPoints(dataFlow, DeviceState.Active);
            foreach (var device in endpoints)
            {
                using (device)
                {
                    var info = TryMapDevice(device, flow, defaultId, probeMixFormat);
                    if (info is not null)
                    {
                        results.Add(info);
                    }
                }
            }
        }
        catch (Exception ex) when (ex is COMException or CoreAudioException or UnauthorizedAccessException)
        {
            _logger?.Warn($"Failed to enumerate {flow} devices: {ex.Message}");
        }

        return results;
    }

    public AudioDeviceInfo? GetDeviceById(string endpointId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (string.IsNullOrWhiteSpace(endpointId))
        {
            return null;
        }

        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var device = enumerator.GetDevice(endpointId);
            if (device is null)
            {
                return null;
            }

            var flow = device.DataFlow == DataFlow.Capture ? AudioDeviceFlow.Capture : AudioDeviceFlow.Render;
            string? defaultId = null;
            if (enumerator.TryGetDefaultAudioEndpoint(device.DataFlow, Role.Multimedia, out var def) && def is not null)
            {
                using (def)
                {
                    defaultId = def.ID;
                }
            }

            return TryMapDevice(device, flow, defaultId, probeMixFormat: true);
        }
        catch (Exception)
        {
            return null;
        }
    }

    public void StartWatching()
    {
        lock (_sync)
        {
            if (_disposed || _notificationClient is not null)
            {
                return;
            }

            try
            {
                _watchEnumerator = new MMDeviceEnumerator();
                _notificationClient = _watchEnumerator.CreateNotificationClient(useSynchronizationContext: false);
                _notificationClient.DeviceAdded += OnDeviceAdded;
                _notificationClient.DeviceRemoved += OnDeviceRemoved;
                _notificationClient.DeviceStateChanged += OnDeviceStateChanged;
                _notificationClient.DefaultDeviceChanged += OnDefaultDeviceChanged;
            }
            catch (Exception ex)
            {
                _logger?.Warn($"Could not register WASAPI endpoint watcher: {ex.Message}");
                StopWatchingCore();
            }
        }
    }

    public void StopWatching()
    {
        lock (_sync)
        {
            StopWatchingCore();
        }
    }

    private void StopWatchingCore()
    {
        if (_notificationClient is not null)
        {
            _notificationClient.DeviceAdded -= OnDeviceAdded;
            _notificationClient.DeviceRemoved -= OnDeviceRemoved;
            _notificationClient.DeviceStateChanged -= OnDeviceStateChanged;
            _notificationClient.DefaultDeviceChanged -= OnDefaultDeviceChanged;
            _notificationClient.Dispose();
            _notificationClient = null;
        }

        _watchEnumerator?.Dispose();
        _watchEnumerator = null;
    }

    private void OnDeviceAdded(object? sender, DeviceNotificationEventArgs e) =>
        DispatchAsync(new DeviceChangeNotification(e.DeviceId ?? string.Empty, null, DeviceChangeKind.Added));

    private void OnDeviceRemoved(object? sender, DeviceNotificationEventArgs e) =>
        DispatchAsync(new DeviceChangeNotification(e.DeviceId ?? string.Empty, null, DeviceChangeKind.Removed));

    private void OnDeviceStateChanged(object? sender, DeviceStateChangedEventArgs e) =>
        DispatchAsync(new DeviceChangeNotification(
            e.DeviceId ?? string.Empty,
            null,
            e.NewState == DeviceState.Active ? DeviceChangeKind.StateChanged : DeviceChangeKind.Removed));

    private void OnDefaultDeviceChanged(object? sender, DefaultDeviceChangedEventArgs e)
    {
        if (e.Role != Role.Multimedia && e.Role != Role.Communications)
        {
            return;
        }

        var flow = e.Flow == DataFlow.Capture ? AudioDeviceFlow.Capture : AudioDeviceFlow.Render;
        DispatchAsync(new DeviceChangeNotification(e.DeviceId ?? string.Empty, flow, DeviceChangeKind.DefaultChanged));
    }

    private void DispatchAsync(DeviceChangeNotification notification)
    {
        ThreadPool.UnsafeQueueUserWorkItem(state =>
        {
            var (svc, notif) = ((WasapiDeviceService, DeviceChangeNotification))state!;
            if (!svc._disposed)
            {
                svc.DeviceChanged?.Invoke(svc, notif);
            }
        }, (this, notification), preferLocal: false);
    }

    private static AudioDeviceInfo? TryMapDevice(MMDevice device, AudioDeviceFlow flow, string? defaultId, bool probeMixFormat)
    {
        try
        {
            var isAvailable = device.State == DeviceState.Active;
            var name = isAvailable ? device.FriendlyName : device.ID;
            AudioFormatInfo? format = null;

            // Avoid activating third-party driver IAudioClient APO DLLs during cold OFF UI dropdown enumeration!
            if (isAvailable && probeMixFormat)
            {
                try
                {
                    using var audioClient = device.CreateAudioClient();
                    format = WasapiFormatHelper.TryConvertWaveFormat(audioClient?.MixFormat);
                }
                catch
                {
                    // MixFormat probe can fail if device is held exclusively by another process; still list endpoint.
                }
            }

            return new AudioDeviceInfo(
                EndpointId: device.ID,
                FriendlyName: name,
                Flow: flow,
                IsDefault: !string.IsNullOrEmpty(defaultId) && string.Equals(device.ID, defaultId, StringComparison.Ordinal),
                IsAvailable: isAvailable,
                NativeFormat: format,
                IsLikelyVirtualCable: RoutingValidator.IsLikelyVirtualCableName(name),
                IsLikelySpeaker: flow == AudioDeviceFlow.Render && RoutingValidator.IsLikelySpeakerName(name),
                IsLikelyBluetooth: RoutingValidator.IsLikelyBluetoothName(name));
        }
        catch
        {
            return null;
        }
    }

    public static (AudioErrorCode Code, string Message) ClassifyAudioException(Exception ex)
    {
        if (ex is UnauthorizedAccessException)
        {
            return (AudioErrorCode.MicDenied,
                "Windows đang chặn quyền truy cập Microphone. Hãy mở Cài đặt Windows -> Quyền riêng tư & Bảo mật -> Microphone (ms-settings:privacy-microphone) và bật quyền cho ứng dụng desktop.");
        }

        if (ex is AudioDeviceDisconnectedException)
        {
            return (AudioErrorCode.DeviceMissing,
                "Thiết bị âm thanh đã bị ngắt kết nối. Vui lòng chọn lại thiết bị và bấm Bắt đầu.");
        }

        if (ex is AudioDeviceInUseException or AudioExclusiveModeNotAllowedException)
        {
            return (AudioErrorCode.DeviceBusy,
                "Thiết bị âm thanh đang bị ứng dụng khác chiếm quyền độc quyền (Exclusive Mode). Hãy đóng ứng dụng kia hoặc chọn thiết bị khác.");
        }

        if (ex is AudioFormatNotSupportedException)
        {
            return (AudioErrorCode.FormatUnsupported,
                "Định dạng âm thanh của thiết bị không được hỗ trợ ở chế độ Shared WASAPI.");
        }

        if (ex is COMException comEx)
        {
            unchecked
            {
                return comEx.HResult switch
                {
                    (int)0x80070005 => (AudioErrorCode.MicDenied,
                        "Truy cập Microphone bị từ chối. Vui lòng cấp quyền Microphone trong Windows Privacy Settings."),
                    (int)0x88890004 => (AudioErrorCode.DeviceMissing,
                        "Thiết bị âm thanh vừa bị rút hoặc vô hiệu hóa."),
                    (int)0x8889000A => (AudioErrorCode.DeviceBusy,
                        "Thiết bị âm thanh đang bận ở chế độ Exclusive Mode."),
                    (int)0x88890008 => (AudioErrorCode.FormatUnsupported,
                        "Định dạng mẫu âm thanh không tương thích."),
                    _ => (AudioErrorCode.DeviceMissing, $"Lỗi kết nối thiết bị WASAPI (0x{comEx.HResult:X8}).")
                };
            }
        }

        return (AudioErrorCode.DeviceMissing, $"Không thể khởi tạo thiết bị âm thanh: {ex.Message}");
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        StopWatching();
    }
}
