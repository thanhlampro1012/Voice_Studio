using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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
    private readonly string? _capturePngPath;
    private readonly DispatcherTimer _meterTimer;
    private readonly GlobalHotkeyManager _hotkeyManager = new();
    private bool _explicitExitRequested;

    public MainWindow(MainViewModel viewModel, bool smokeExit = false, string? capturePngPath = null)
    {
        InitializeComponent();
        _vm = viewModel;
        _smokeExit = smokeExit || !string.IsNullOrWhiteSpace(capturePngPath);
        _capturePngPath = capturePngPath;
        DataContext = _vm;

        // Fit cleanly inside small / high-DPI screens (e.g. 1366x768 @ 125%/150% DPI, SYS-04)
        var workArea = SystemParameters.WorkArea;
        if (Width > workArea.Width - 16)
        {
            Width = Math.Max(MinWidth, workArea.Width - 16);
        }
        if (Height > workArea.Height - 16)
        {
            Height = Math.Max(MinHeight, workArea.Height - 16);
        }

        // 16.6 FPS UI meter refresh (60 ms) per docs/02_UX.md & docs/05_PERFORMANCE.md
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
        Topmost = true;
        Activate();
        Topmost = false;
        Focus();
        UpdateMeterTimerRunningState();
    }

    public void RequestExplicitExit()
    {
        if (_vm.IsRecording)
        {
            RestoreFromTray();
            var prompt = _vm.Strings.IsEnglish
                ? "WAV recording is in progress. Finalize and save the recording before exiting?"
                : "Đang ghi âm WAV. Bạn có muốn hoàn tất lưu bản thu và thoát ứng dụng không?";
            var res = MessageBox.Show(this, prompt, "Voice Studio", MessageBoxButton.YesNo, MessageBoxImage.Question);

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
        _hotkeyManager.MuteHotkeyPressed += (_, _) => Dispatcher.BeginInvoke(() => _vm.MasterMute = !_vm.MasterMute);
        _vm.HotkeyChangeRequested += ApplyHotkeyBinding;
        _vm.MuteHotkeyChangeRequested += ApplyMuteHotkeyBinding;

        if (_vm.CurrentSettings.Hotkey is not null)
        {
            ApplyHotkeyBinding(_vm.CurrentSettings.Hotkey);
        }
        if (_vm.CurrentSettings.MuteHotkey is not null)
        {
            ApplyMuteHotkeyBinding(_vm.CurrentSettings.MuteHotkey);
        }
    }

    private void ApplyHotkeyBinding(HotkeyBinding? binding)
    {
        _hotkeyManager.TryApplyBinding(binding, out var msg, _vm.Strings.IsEnglish);
        _vm.HotkeyStatusText = msg;
    }

    private void ApplyMuteHotkeyBinding(HotkeyBinding? binding)
    {
        _hotkeyManager.TryApplyMuteBinding(binding, out var msg, _vm.Strings.IsEnglish);
        _vm.MuteHotkeyStatusText = msg;
    }

    private void OnMainWindowContentRendered(object? sender, EventArgs e)
    {
        ContentRendered -= OnMainWindowContentRendered;
        if (!string.IsNullOrWhiteSpace(_capturePngPath))
        {
            _explicitExitRequested = true;
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
            {
                try
                {
                    CaptureVisualToPng(_capturePngPath);
                }
                finally
                {
                    Close();
                    Application.Current?.Shutdown(0);
                }
            });
            return;
        }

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

        GC.Collect(1, GCCollectionMode.Optimized, blocking: false);
        UpdateMeterTimerRunningState();
    }

    private void CaptureVisualToPng(string outputPath)
    {
        UpdateLayout();
        if (Content is not FrameworkElement root || root.ActualWidth <= 0 || root.ActualHeight <= 0)
        {
            return;
        }

        const double dpi = 144.0; // Crisp 1.5x HiDPI render
        var scale = dpi / 96.0;
        var pxW = Math.Max(1, (int)Math.Ceiling(root.ActualWidth * scale));
        var pxH = Math.Max(1, (int)Math.Ceiling(root.ActualHeight * scale));

        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(Background, null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
            dc.DrawRectangle(new VisualBrush(root), null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
        }

        var rtb = new RenderTargetBitmap(pxW, pxH, dpi, dpi, PixelFormats.Pbgra32);
        rtb.Render(dv);

        var dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(outputPath);
        encoder.Save(fs);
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
            var prompt = _vm.Strings.IsEnglish
                ? "Recording is active. Finalize and save your WAV recording before closing?"
                : "Đang ghi âm WAV. Bạn có muốn hoàn tất lưu bản thu trước khi thoát không?";
            var res = MessageBox.Show(this, prompt, "Voice Studio", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);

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

    private void OnSystemSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason == SessionSwitchReason.SessionLock)
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (_vm.IsLive || _vm.IsRecording)
                {
                    _ = _vm.ToggleLiveAsync();
                    _vm.StatusBannerMessage = _vm.Strings.IsEnglish
                        ? "Auto-stopped Live & finalized recording on Windows Lock for privacy."
                        : "Đã tự động dừng Live & hoàn tất bản thu khi khóa máy Windows.";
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
                    _vm.StatusBannerMessage = _vm.Strings.IsEnglish
                        ? "Auto-stopped Live audio before system Sleep."
                        : "Đã tự động dừng Live trước khi máy chuyển sang chế độ Ngủ (Sleep).";
                }
            });
        }
    }

    // Preset Dialog Handlers
    private void OnSaveNewPresetClicked(object sender, RoutedEventArgs e)
    {
        var title = _vm.Strings.IsEnglish ? "Save New Preset" : "Lưu Preset mới";
        var prompt = _vm.Strings.IsEnglish ? "Preset name (max 64 characters):" : "Nhập tên Preset (tối đa 64 ký tự):";
        var defVal = _vm.Strings.IsEnglish ? "My Studio Voice" : "Giọng của tôi";
        var dlg = new TextPromptDialog(title, prompt, defVal, _vm.Strings.IsEnglish) { Owner = this };
        if (dlg.ShowDialog() == true)
        {
            try { _vm.SaveNewUserPreset(dlg.ResultText); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, title, MessageBoxButton.OK, MessageBoxImage.Warning); }
        }
    }

    private void OnDuplicatePresetClicked(object sender, RoutedEventArgs e)
    {
        try { _vm.DuplicateCurrentPreset(); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Voice Studio", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void OnRenamePresetClicked(object sender, RoutedEventArgs e)
    {
        if (_vm.SelectedPreset is not { IsFactory: false } cur) return;
        var title = _vm.Strings.IsEnglish ? "Rename Preset" : "Đổi tên Preset";
        var prompt = _vm.Strings.IsEnglish ? "New preset name:" : "Tên mới cho Preset:";
        var dlg = new TextPromptDialog(title, prompt, cur.Name, _vm.Strings.IsEnglish) { Owner = this };
        if (dlg.ShowDialog() == true)
        {
            try { _vm.RenameSelectedUserPreset(dlg.ResultText); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, title, MessageBoxButton.OK, MessageBoxImage.Warning); }
        }
    }

    private void OnDeletePresetClicked(object sender, RoutedEventArgs e)
    {
        if (_vm.SelectedPreset is not { IsFactory: false } cur) return;
        var msg = _vm.Strings.IsEnglish ? $"Delete user preset '{cur.Name}'?" : $"Bạn có chắc muốn xóa Preset '{cur.Name}' không?";
        if (MessageBox.Show(this, msg, "Voice Studio", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
        {
            _vm.DeleteSelectedUserPreset();
        }
    }

    private void OnImportPresetClicked(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = "Import Preset JSON", Filter = "JSON Preset (*.json)|*.json" };
        if (dlg.ShowDialog(this) == true)
        {
            try { _vm.ImportPresetFile(dlg.FileName); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Voice Studio", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }
    }

    private void OnExportPresetClicked(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Title = "Export Preset JSON",
            Filter = "JSON Preset (*.json)|*.json",
            FileName = "voicestudio_preset.json"
        };
        if (dlg.ShowDialog(this) == true)
        {
            try { _vm.ExportCurrentPresetFile(dlg.FileName); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Voice Studio", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }
    }

    // Karaoke Handlers
    private void OnOpenKaraokeTrackClicked(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Open Karaoke Backing Track",
            Filter = "Audio Files (*.wav;*.mp3)|*.wav;*.mp3|All Files (*.*)|*.*"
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
            Title = "Open LRC Lyrics File",
            Filter = "LRC Lyrics (*.lrc)|*.lrc|All Files (*.*)|*.*"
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
            Title = "Choose WAV Recording Folder",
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
        catch (Exception ex)
        {
            _vm.StatusBannerMessage = ex.Message;
        }
    }

    private void OnPlayRecordingClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: RecordingEntry entry })
        {
            _vm.PlayOrStopRecordingPreview(entry);
        }
    }

    private void OnRevealRecordingClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: RecordingEntry entry } && File.Exists(entry.FilePath))
        {
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{entry.FilePath}\"") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                _vm.StatusBannerMessage = ex.Message;
            }
        }
    }

    private void OnDeleteRecordingClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: RecordingEntry entry })
        {
            var msg = _vm.Strings.IsEnglish
                ? $"Permanently delete '{entry.FileName}' from disk?"
                : $"Xóa vĩnh viễn tệp '{entry.FileName}' khỏi ổ đĩa?";
            if (MessageBox.Show(this, msg, "Voice Studio", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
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
            var msg = _vm.Strings.IsEnglish ? $"Discard unfinished file '{cand.FileName}'?" : $"Xóa tệp ghi dở '{cand.FileName}'?";
            if (MessageBox.Show(this, msg, "Voice Studio", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            {
                _vm.DiscardPartialFile(cand);
            }
        }
    }

    // Settings Backup / Restore / Redacted Diagnostics / Factory Reset
    private void OnExportSettingsClicked(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Title = "Backup Voice Studio Settings",
            Filter = "JSON Settings (*.json)|*.json",
            FileName = "voicestudio_settings_backup.json"
        };
        if (dlg.ShowDialog(this) == true)
        {
            try { _vm.ExportSettingsToFile(dlg.FileName); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Voice Studio", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }
    }

    private void OnImportSettingsClicked(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Restore Voice Studio Settings",
            Filter = "JSON Settings (*.json)|*.json"
        };
        if (dlg.ShowDialog(this) == true)
        {
            _vm.ImportSettingsFromFile(dlg.FileName);
        }
    }

    private void OnExportDiagnosticsClicked(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Title = "Export Redacted Diagnostics Report",
            Filter = "Text Report (*.txt)|*.txt",
            FileName = $"voicestudio_diagnostics_{DateTime.Now:yyyyMMdd_HHmm}.txt"
        };
        if (dlg.ShowDialog(this) == true)
        {
            try
            {
                File.WriteAllText(dlg.FileName, _vm.BuildRedactedDiagnosticsText(), new UTF8Encoding(false));
                _vm.StatusBannerMessage = _vm.Strings.IsEnglish
                    ? $"Exported redacted diagnostics to: {Path.GetFileName(dlg.FileName)}"
                    : $"Đã xuất báo cáo chẩn đoán ẩn danh ra: {Path.GetFileName(dlg.FileName)}";
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Voice Studio", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }
    }

    private void OnFactoryResetClicked(object sender, RoutedEventArgs e)
    {
        var msg = _vm.Strings.IsEnglish
            ? "Reset all settings to safe defaults? (Your custom presets and saved WAV recordings will be kept)."
            : "Đặt lại toàn bộ cài đặt về mặc định an toàn? (Các Preset và bản thu WAV của bạn vẫn được giữ nguyên).";
        if (MessageBox.Show(this, msg, "Voice Studio", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
        {
            _vm.FactoryResetSettings();
        }
    }
}
