using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Microsoft.Win32;
using VoiceStudio.App.Interop;
using VoiceStudio.App.ViewModels;
using VoiceStudio.App.Views;
using VoiceStudio.Core.Contracts;

namespace VoiceStudio.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly bool _smokeExit;
    private readonly DispatcherTimer _meterTimer;
    private readonly GlobalHotkeyManager _hotkeyManager = new();
    private bool _explicitExitRequested;

    public MainWindow(MainViewModel viewModel, bool smokeExit = false)
    {
        InitializeComponent();
        _vm = viewModel;
        _smokeExit = smokeExit;
        DataContext = _vm;

        // 16.6 FPS UI meter refresh (60 ms) per docs/02_UX.md & docs/05_PERFORMANCE.md (15–20 Hz budget)
        _meterTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(60)
        };
        _meterTimer.Tick += (_, _) => _vm.PollUiTelemetry();

        SourceInitialized += OnWindowSourceInitialized;
        ContentRendered += OnMainWindowContentRendered;
        StateChanged += OnWindowStateChanged;
        IsVisibleChanged += (_, _) => UpdateMeterTimerRunningState();
        Closing += OnMainWindowClosing;

        if (!_smokeExit)
        {
            SystemEvents.SessionSwitch += OnSystemSessionSwitch;
            SystemEvents.PowerModeChanged += OnSystemPowerModeChanged;
        }
    }

    public void RestoreFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }
        Activate();
        UpdateMeterTimerRunningState();
    }

    public void RequestExplicitExit()
    {
        if (_vm.IsRecording)
        {
            RestoreFromTray();
            var res = MessageBox.Show(
                this,
                "Đang ghi âm WAV. Bạn có muốn hoàn tất lưu bản thu và thoát ứng dụng không?",
                "Voice Studio — Đang ghi âm",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (res != MessageBoxResult.Yes)
            {
                return;
            }

            _vm.StopAndIndexRecordingAsync().GetAwaiter().GetResult();
        }

        _explicitExitRequested = true;
        Close();
    }

    private void OnWindowSourceInitialized(object? sender, EventArgs e)
    {
        if (_smokeExit)
        {
            return;
        }

        _hotkeyManager.AttachWindow(this);
        _hotkeyManager.HotkeyPressed += (_, _) => Dispatcher.BeginInvoke(() => _ = _vm.ToggleLiveAsync());
        _vm.HotkeyChangeRequested += ApplyHotkeyBinding;

        if (_vm.CurrentSettings.Hotkey is not null)
        {
            ApplyHotkeyBinding(_vm.CurrentSettings.Hotkey);
        }
    }

    private void ApplyHotkeyBinding(HotkeyBinding? binding)
    {
        _hotkeyManager.TryApplyBinding(binding, out var msg);
        _vm.HotkeyStatusText = msg;
    }

    private void OnMainWindowContentRendered(object? sender, EventArgs e)
    {
        ContentRendered -= OnMainWindowContentRendered;
        if (_smokeExit)
        {
            _explicitExitRequested = true;
            Dispatcher.BeginInvoke(() =>
            {
                Close();
                Application.Current?.Shutdown(0);
            });
            return;
        }

        // Reclaim transient startup XAML/BAML parser allocations once initial window renders
        GC.Collect(1, GCCollectionMode.Optimized, blocking: false);
        UpdateMeterTimerRunningState();
    }

    private void OnWindowStateChanged(object? sender, EventArgs e) => UpdateMeterTimerRunningState();

    private void UpdateMeterTimerRunningState()
    {
        if (_smokeExit)
        {
            return;
        }

        var shouldRun = IsVisible && WindowState != WindowState.Minimized;
        if (shouldRun && !_meterTimer.IsEnabled)
        {
            _meterTimer.Start();
        }
        else if (!shouldRun && _meterTimer.IsEnabled)
        {
            _meterTimer.Stop();
        }
    }

    private void OnMainWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (!_explicitExitRequested && !_smokeExit && _vm.MinimizeToTray)
        {
            e.Cancel = true;
            Hide();
            UpdateMeterTimerRunningState();
            return;
        }

        if (!_smokeExit && _vm.IsRecording)
        {
            var res = MessageBox.Show(
                this,
                "Đang ghi âm WAV. Bạn có muốn hoàn tất lưu bản thu trước khi thoát không?",
                "Voice Studio",
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Question);

            if (res == MessageBoxResult.Cancel)
            {
                e.Cancel = true;
                return;
            }

            if (res == MessageBoxResult.Yes)
            {
                _vm.StopAndIndexRecordingAsync().GetAwaiter().GetResult();
            }
        }

        _meterTimer.Stop();
        if (!_smokeExit)
        {
            SystemEvents.SessionSwitch -= OnSystemSessionSwitch;
            SystemEvents.PowerModeChanged -= OnSystemPowerModeChanged;
        }
        _hotkeyManager.Dispose();
        Application.Current?.Shutdown(0);
    }

    private void OnExplicitExitClicked(object sender, RoutedEventArgs e) => RequestExplicitExit();

    // Stop live capture & finalize partial recording on Windows Lock / Sleep (docs/08_CONTRACTS.md, V-09, SYS-05)
    private void OnSystemSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason == SessionSwitchReason.SessionLock)
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (_vm.IsLive || _vm.IsRecording)
                {
                    _ = _vm.ToggleLiveAsync();
                    _vm.StatusBannerMessage = "Đã tự động dừng Live & hoàn tất bản thu khi khóa máy Windows (an toàn quyền riêng tư).";
                }
            });
        }
    }

    private void OnSystemPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Suspend)
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (_vm.IsLive || _vm.IsRecording)
                {
                    _ = _vm.ToggleLiveAsync();
                    _vm.StatusBannerMessage = "Đã tự động dừng Live trước khi máy chuyển sang chế độ Ngủ (Sleep).";
                }
            });
        }
    }

    // Preset Dialog Handlers
    private void OnSaveNewPresetClicked(object sender, RoutedEventArgs e)
    {
        var dlg = new TextPromptDialog("Lưu Preset mới", "Nhập tên Preset (hỗ trợ tiếng Việt có dấu, tối đa 64 ký tự):", "Giọng của tôi")
        {
            Owner = this
        };
        if (dlg.ShowDialog() == true)
        {
            try { _vm.SaveNewUserPreset(dlg.ResultText); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Lỗi lưu Preset", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }
    }

    private void OnDuplicatePresetClicked(object sender, RoutedEventArgs e)
    {
        try { _vm.DuplicateCurrentPreset(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Lỗi nhân bản", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void OnRenamePresetClicked(object sender, RoutedEventArgs e)
    {
        if (_vm.SelectedPreset is not { IsFactory: false } cur) return;
        var dlg = new TextPromptDialog("Đổi tên Preset", "Tên mới cho Preset:", cur.Name) { Owner = this };
        if (dlg.ShowDialog() == true)
        {
            try { _vm.RenameSelectedUserPreset(dlg.ResultText); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Lỗi đổi tên", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }
    }

    private void OnDeletePresetClicked(object sender, RoutedEventArgs e)
    {
        if (_vm.SelectedPreset is not { IsFactory: false } cur) return;
        if (MessageBox.Show(this, $"Bạn có chắc muốn xóa Preset '{cur.Name}' không?", "Xác nhận xóa Preset", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
        {
            _vm.DeleteSelectedUserPreset();
        }
    }

    private void OnImportPresetClicked(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = "Nhập tệp Preset JSON", Filter = "JSON Preset (*.json)|*.json" };
        if (dlg.ShowDialog(this) == true)
        {
            try { _vm.ImportPresetFile(dlg.FileName); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Preset không hợp lệ", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }
    }

    private void OnExportPresetClicked(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Title = "Xuất Preset ra JSON",
            Filter = "JSON Preset (*.json)|*.json",
            FileName = "voicestudio_preset.json"
        };
        if (dlg.ShowDialog(this) == true)
        {
            try { _vm.ExportCurrentPresetFile(dlg.FileName); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Lỗi xuất Preset", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }
    }

    // Karaoke Handlers
    private void OnOpenKaraokeTrackClicked(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Chọn tệp nhạc nền Karaoke",
            Filter = "Tệp âm thanh (*.wav;*.mp3)|*.wav;*.mp3|Tất cả tệp (*.*)|*.*"
        };
        if (dlg.ShowDialog(this) == true)
        {
            _vm.LoadKaraokeTrackFile(dlg.FileName);
        }
    }

    private void OnOpenLrcFileClicked(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Chọn tệp lời bài hát LRC",
            Filter = "Tệp lời LRC (*.lrc)|*.lrc|Tất cả tệp (*.*)|*.*"
        };
        if (dlg.ShowDialog(this) == true)
        {
            _vm.LoadLrcFile(dlg.FileName);
        }
    }

    private void OnKaraokeAreaFileDrop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files || files.Length == 0) return;

        foreach (var f in files)
        {
            var ext = Path.GetExtension(f);
            if (string.Equals(ext, ".lrc", StringComparison.OrdinalIgnoreCase))
            {
                _vm.LoadLrcFile(f);
            }
            else
            {
                _vm.LoadKaraokeTrackFile(f);
            }
        }
    }

    private void OnKaraokeSeekDragStarted(object sender, DragStartedEventArgs e) =>
        _vm.SetSeekDragState(true);

    private void OnKaraokeSeekDragCompleted(object sender, DragCompletedEventArgs e)
    {
        if (sender is Slider s)
        {
            _vm.SetSeekDragState(false, s.Value);
        }
    }

    // Recordings Handlers
    private void OnChooseRecordingFolderClicked(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog
        {
            Title = "Chọn thư mục lưu bản thu WAV",
            InitialDirectory = Directory.Exists(_vm.EffectiveRecordingDirectory)
                ? _vm.EffectiveRecordingDirectory
                : Environment.GetFolderPath(Environment.SpecialFolder.MyMusic)
        };
        if (dlg.ShowDialog(this) == true)
        {
            _vm.SetRecordingDirectory(dlg.FolderName);
        }
    }

    private void OnOpenRecordingFolderClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(_vm.EffectiveRecordingDirectory);
            Process.Start(new ProcessStartInfo(_vm.EffectiveRecordingDirectory) { UseShellExecute = true });
        }
        catch
        {
        }
    }

    private void OnPlayRecordingClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: RecordingEntry entry })
        {
            _vm.PlayOrStopRecordingPreview(entry);
        }
    }

    private void OnDeleteRecordingClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: RecordingEntry entry })
        {
            if (MessageBox.Show(this, $"Xóa vĩnh viễn tệp '{entry.FileName}' khỏi ổ đĩa?", "Xác nhận xóa bản thu", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
            {
                _vm.DeleteRecordingEntry(entry);
            }
        }
    }

    private void OnRecoverPartialClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: PartialRecordingCandidate cand })
        {
            _vm.RecoverPartialFile(cand);
        }
    }

    private void OnDiscardPartialClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: PartialRecordingCandidate cand })
        {
            if (MessageBox.Show(this, $"Xóa tệp ghi dở '{cand.FileName}'?", "Xác nhận xóa", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                _vm.DiscardPartialFile(cand);
            }
        }
    }

    // Settings Backup / Restore / Factory Reset
    private void OnExportSettingsClicked(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Title = "Sao lưu cài đặt Voice Studio",
            Filter = "JSON Settings (*.json)|*.json",
            FileName = "voicestudio_settings_backup.json"
        };
        if (dlg.ShowDialog(this) == true)
        {
            try { _vm.ExportSettingsToFile(dlg.FileName); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Lỗi sao lưu", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }
    }

    private void OnImportSettingsClicked(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Khôi phục cài đặt Voice Studio",
            Filter = "JSON Settings (*.json)|*.json"
        };
        if (dlg.ShowDialog(this) == true)
        {
            _vm.ImportSettingsFromFile(dlg.FileName);
        }
    }

    private void OnFactoryResetClicked(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, "Đặt lại toàn bộ cài đặt về mặc định an toàn? (Các Preset và bản thu WAV của bạn vẫn được giữ nguyên).", "Xác nhận đặt lại", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
        {
            _vm.FactoryResetSettings();
        }
    }
}
