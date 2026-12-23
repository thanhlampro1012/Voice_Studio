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
                "Windows đang chặn mic. Mở Cài đặt Windows, vào Quyền riêng tư và bảo mật, chọn Micrô, rồi cho phép ứng dụng máy tính.");
        }

        if (ex is AudioDeviceDisconnectedException)
        {
            return (AudioErrorCode.DeviceMissing,
                "Thiết bị vừa bị rút ra. Chọn lại thiết bị rồi bấm Bật mic.");
        }

        if (ex is AudioDeviceInUseException or AudioExclusiveModeNotAllowedException)
        {
            return (AudioErrorCode.DeviceBusy,
                "Ứng dụng khác đang giữ riêng thiết bị này. Đóng nó lại hoặc chọn thiết bị khác.");
        }

        if (ex is AudioFormatNotSupportedException)
        {
            return (AudioErrorCode.FormatUnsupported,
                "Thiết bị này dùng định dạng Voice Studio chưa hỗ trợ.");
        }

        if (ex is COMException comEx)
        {
            unchecked
            {
                return comEx.HResult switch
                {
                    (int)0x80070005 => (AudioErrorCode.MicDenied,
                        "Windows đang chặn mic. Cho phép ứng dụng máy tính dùng micrô trong Cài đặt Windows."),
                    (int)0x88890004 => (AudioErrorCode.DeviceMissing,
                        "Thiết bị vừa bị rút hoặc bị tắt."),
                    (int)0x8889000A => (AudioErrorCode.DeviceBusy,
                        "Ứng dụng khác đang giữ riêng thiết bị này."),
                    (int)0x88890008 => (AudioErrorCode.FormatUnsupported,
                        "Thiết bị này dùng định dạng Voice Studio chưa hỗ trợ."),
                    _ => (AudioErrorCode.DeviceMissing, $"Không mở được thiết bị (mã 0x{comEx.HResult:X8}).")
                };
            }
        }

        return (AudioErrorCode.DeviceMissing, $"Không mở được thiết bị: {ex.Message}");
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
