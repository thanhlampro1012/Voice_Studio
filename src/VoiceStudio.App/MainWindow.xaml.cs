using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using VoiceStudio.App.Interop;
using VoiceStudio.App.Services;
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
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(6) };
    private readonly GlobalHotkeyManager _hotkeyManager = new();
    private bool _explicitExitRequested;

    public MainWindow(MainViewModel viewModel, bool smokeExit = false, string? capturePngPath = null)
    {
        _vm = viewModel;
        PaintStage(animate: false);
        InitializeComponent();
        Stage.Background = new SolidColorBrush(_vm.CurrentLook.Stage);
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
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            if (!_vm.HasErrorBanner)
            {
                _vm.StatusBannerMessage = string.Empty;
            }
        };
        _vm.PropertyChanged += OnViewModelChanged;
        PreviewKeyDown += OnPadKey;
        MouseMove += (_, e) => Face.LookAt(e.GetPosition(Face));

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

    private bool _exitingWithRecording;

    public async void RequestExplicitExit()
    {
        if (_exitingWithRecording)
        {
            return;
        }

        if (_vm.IsRecording)
        {
            _exitingWithRecording = true;
            try
            {
                RestoreFromTray();
                if (!AskDialog.Show(this, T("Đang ghi dở", "Still recording"), T("Lưu bản thu rồi thoát?", "Save the recording and quit?"), T("Lưu rồi thoát", "Save and quit"), T("Ghi tiếp", "Keep recording")))
                {
                    return;
                }

                await _vm.StopAndIndexRecordingAsync();
            }
            catch
            {
                // Still proceed with shutdown even if indexing throws
            }
            finally
            {
                _exitingWithRecording = false;
            }
        }

        _explicitExitRequested = true;
        Close();
    }

    private void OnWindowSourceInitialized(object? sender, EventArgs e)
    {
        PaintTitleBar();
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
            e.Cancel = true;
            if (_exitingWithRecording)
            {
                return;
            }

            _exitingWithRecording = true;
            if (!AskDialog.Show(this, T("Đang ghi dở", "Still recording"), T("Lưu bản thu rồi thoát?", "Save the recording and quit?"), T("Lưu rồi thoát", "Save and quit"), T("Ghi tiếp", "Keep recording")))
            {
                _exitingWithRecording = false;
                return;
            }

            _ = FinishRecordingAndCloseAsync();
            return;
        }

        _meterTimer.Stop();
        _toastTimer.Stop();
        if (!_smokeExit)
        {
            SystemEvents.SessionSwitch -= OnSystemSessionSwitch;
            SystemEvents.PowerModeChanged -= OnSystemPowerModeChanged;
        }
        _hotkeyManager.Dispose();
        Application.Current?.Shutdown(0);
    }

    private async Task FinishRecordingAndCloseAsync()
    {
        try
        {
            // Yield past the active Closing event so WPF does not swallow Close() when FinalizeAsync completes synchronously.
            await Task.Yield();
            await _vm.StopAndIndexRecordingAsync();
        }
        catch
        {
            // Ignore finalization error so user can still quit cleanly
        }
        finally
        {
            _exitingWithRecording = false;
            _explicitExitRequested = true;
            Close();
        }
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
                    _vm.StatusBannerMessage = T("Bạn khóa máy nên mic đã tắt. Bản thu dở đã được lưu.", "You locked the computer, so the mic is off. Any recording was saved.");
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
                    _vm.StatusBannerMessage = T("Máy đi ngủ nên mic đã tắt.", "The computer went to sleep, so the mic is off.");
                }
            });
        }
    }

    private string T(string vi, string en) => _vm.Strings.IsEnglish ? en : vi;

    private void OnViewModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(MainViewModel.CurrentLook))
        {
            PaintStage(animate: !_vm.ReduceMotion && IsLoaded);
        }
        if (e.PropertyName == nameof(MainViewModel.StatusBannerMessage))
        {
            _toastTimer.Stop();
            if (!string.IsNullOrWhiteSpace(_vm.StatusBannerMessage))
            {
                _toastTimer.Start();
            }
        }
    }

    private void PaintStage(bool animate)
    {
        var look = _vm.CurrentLook;
        Resources["StageBrush"] = new SolidColorBrush(look.Stage);
        Resources["StageInkBrush"] = new SolidColorBrush(look.Ink);
        Resources["StageSoftBrush"] = new SolidColorBrush(look.Soft);
        PaintTitleBar();

        // Nền lớn có cọ riêng, không bị khóa, nên chuyển màu dần được.
        if (Stage?.Background is not SolidColorBrush { IsFrozen: false } backdrop)
        {
            return;
        }
        if (animate)
        {
            backdrop.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(look.Stage, TimeSpan.FromMilliseconds(240)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
        }
        else
        {
            backdrop.BeginAnimation(SolidColorBrush.ColorProperty, null);
            backdrop.Color = look.Stage;
        }
    }

    /// <summary>Tô thanh tiêu đề cùng màu với giọng. Windows 10 không hỗ trợ thì giữ màu mặc định.</summary>
    private void PaintTitleBar()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }
        var look = _vm.CurrentLook;
        var caption = look.Stage.R | (look.Stage.G << 8) | (look.Stage.B << 16);
        var text = look.Ink.R | (look.Ink.G << 8) | (look.Ink.B << 16);
        _ = DwmSetWindowAttribute(handle, 35, ref caption, sizeof(int));
        _ = DwmSetWindowAttribute(handle, 36, ref text, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private void OnToastClosed(object sender, RoutedEventArgs e) => _vm.StatusBannerMessage = string.Empty;

    /// <summary>Phím số bấm tiếng động khi đang mở trang Tiếng động.</summary>
    private void OnPadKey(object sender, KeyEventArgs e)
    {
        if (_vm.SelectedTabIndex != 2 || Keyboard.Modifiers != ModifierKeys.None || e.IsRepeat)
        {
            return;
        }
        var n = e.Key switch
        {
            >= Key.D0 and <= Key.D9 => e.Key - Key.D0,
            >= Key.NumPad0 and <= Key.NumPad9 => e.Key - Key.NumPad0,
            _ => -1
        };
        var index = n == 0 ? 9 : n - 1;
        if (n >= 0 && index < _vm.Pads.Count)
        {
            _vm.TriggerPad(_vm.Pads[index]);
            e.Handled = true;
        }
    }

    private void OnOpenMenu(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { ContextMenu: { } menu } button)
        {
            return;
        }
        menu.PlacementTarget = button;
        menu.Placement = PlacementMode.Bottom;
        menu.DataContext = _vm;
        foreach (var item in menu.Items.OfType<MenuItem>())
        {
            item.Header = item.Tag switch
            {
                "Rename" => _vm.Strings.MenuRenameRec,
                "Reveal" => _vm.Strings.MenuReveal,
                "Delete" => _vm.Strings.MenuDeleteRec,
                _ => item.Header
            };
        }
        menu.IsOpen = true;
    }

    private void OnStepNumberLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is TextBlock text && int.TryParse(text.Text, out var i))
        {
            text.Text = $"{i + 1}";
        }
    }

    private void Try(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            _vm.StatusBannerMessage = ex.Message;
        }
    }

    private bool AskName(string title, string value, out string name)
    {
        var dlg = new TextPromptDialog(title, value, _vm.Strings.IsEnglish) { Owner = this };
        var ok = dlg.ShowDialog() == true;
        name = dlg.ResultText;
        return ok;
    }

    private bool PickFile(string title, string filter, out string path)
    {
        var dlg = new OpenFileDialog { Title = title, Filter = filter };
        var ok = dlg.ShowDialog(this) == true;
        path = dlg.FileName;
        return ok;
    }

    private bool PickTarget(string title, string filter, string name, out string path)
    {
        var dlg = new SaveFileDialog { Title = title, Filter = filter, FileName = name };
        var ok = dlg.ShowDialog(this) == true;
        path = dlg.FileName;
        return ok;
    }

    private string AudioFilter => T("Tệp âm thanh", "Audio files") + " (*.wav;*.mp3)|*.wav;*.mp3";

    // Giọng
    private void OnSaveNewPresetClicked(object sender, RoutedEventArgs e)
    {
        if (AskName(T("Đặt tên cho giọng này", "Name this voice"), T($"{_vm.CurrentName} của mình", $"My {_vm.CurrentName}"), out var name))
        {
            Try(() => _vm.SaveNewUserPreset(name));
            VoiceGrid.BringIntoView();
        }
    }

    private void OnDuplicatePresetClicked(object sender, RoutedEventArgs e) 
    {
        Try(_vm.DuplicateCurrentPreset);
        VoiceGrid.BringIntoView();
    }

    private void OnRenamePresetClicked(object sender, RoutedEventArgs e)
    {
        if (_vm.SelectedPreset is { IsFactory: false } cur && AskName(T("Đổi tên giọng", "Rename this voice"), cur.Name, out var name))
        {
            Try(() => _vm.RenameSelectedUserPreset(name));
        }
    }

    private void OnDeletePresetClicked(object sender, RoutedEventArgs e)
    {
        if (_vm.SelectedPreset is { IsFactory: false } cur &&
            AskDialog.Show(this, T($"Xóa giọng {cur.Name}?", $"Delete {cur.Name}?"), T("Giọng này sẽ mất hẳn.", "It will be gone for good."), T("Xóa", "Delete"), T("Giữ lại", "Keep it")))
        {
            _vm.DeleteSelectedUserPreset();
        }
    }

    private void OnImportPresetClicked(object sender, RoutedEventArgs e)
    {
        if (PickFile(T("Mở tệp giọng", "Open a voice file"), "JSON (*.json)|*.json", out var path))
        {
            Try(() => _vm.ImportPresetFile(path));
        }
    }

    private void OnExportPresetClicked(object sender, RoutedEventArgs e)
    {
        if (PickTarget(T("Lưu giọng ra tệp", "Save voice to a file"), "JSON (*.json)|*.json", $"{_vm.CurrentName}.json", out var path))
        {
            Try(() => _vm.ExportCurrentPresetFile(path));
        }
    }

    // Hát
    private void OnTrailLoaded(object sender, RoutedEventArgs e)
    {
        var trail = (PitchTrail)sender;
        _vm.PitchSampled += trail.Push;
        _vm.PitchCleared += trail.Clear;
    }

    private void OnTrailUnloaded(object sender, RoutedEventArgs e)
    {
        var trail = (PitchTrail)sender;
        _vm.PitchSampled -= trail.Push;
        _vm.PitchCleared -= trail.Clear;
    }

    private void OnOpenKaraokeTrackClicked(object sender, RoutedEventArgs e)
    {
        if (PickFile(T("Mở nhạc", "Open music"), AudioFilter, out var path))
        {
            _vm.LoadKaraokeTrackFile(path);
        }
    }

    private void OnOpenLrcFileClicked(object sender, RoutedEventArgs e)
    {
        if (PickFile(T("Mở lời", "Open lyrics"), "LRC (*.lrc)|*.lrc", out var path))
        {
            _vm.LoadLrcFile(path);
        }
    }

    private static string[] DroppedFiles(DragEventArgs e) =>
        e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] files ? files : [];

    private void OnSingDrop(object sender, DragEventArgs e)
    {
        // Nhạc trước, lời sau, vì mở nhạc mới sẽ xóa lời cũ.
        foreach (var f in DroppedFiles(e).OrderBy(f => f.EndsWith(".lrc", StringComparison.OrdinalIgnoreCase)))
        {
            if (f.EndsWith(".lrc", StringComparison.OrdinalIgnoreCase))
            {
                _vm.LoadLrcFile(f);
            }
            else
            {
                _vm.LoadKaraokeTrackFile(f);
            }
        }
    }

    private void OnSeekDragStarted(object sender, DragStartedEventArgs e) => _vm.SetSeekDragState(true);

    private void OnSeekDragCompleted(object sender, DragCompletedEventArgs e)
    {
        if (sender is Slider s)
        {
            _vm.SetSeekDragState(false, s.Value);
        }
    }

    private void OnSeekClicked(object sender, MouseButtonEventArgs e)
    {
        if (sender is Slider s)
        {
            _vm.SetSeekDragState(false, s.Value);
        }
    }

    // Tiếng động
    private void OnAddSoundClicked(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = T("Chọn tiếng để thêm", "Pick sounds to add"), Filter = AudioFilter, Multiselect = true };
        if (dlg.ShowDialog(this) == true)
        {
            _ = _vm.AddSoundFilesAsync(dlg.FileNames);
        }
    }

    private void OnSoundDrop(object sender, DragEventArgs e) => _ = _vm.AddSoundFilesAsync(DroppedFiles(e));

    // Bản thu
    private void OnPlayRowClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: RecordingRow row })
        {
            _vm.PlayOrStopRecording(row);
        }
    }

    private void OnConvertRowClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: RecordingRow row })
        {
            _ = _vm.ConvertFileAsync(row.Entry.FilePath, row.Title.Replace(':', 'h'));
        }
    }

    private void OnConvertFileClicked(object sender, RoutedEventArgs e)
    {
        if (PickFile(T($"Chọn tệp để đổi sang {_vm.CurrentName}", $"Pick a file to turn into {_vm.CurrentName}"), AudioFilter, out var path))
        {
            _ = _vm.ConvertFileAsync(path);
        }
    }

    private async void OnRecordingDrop(object sender, DragEventArgs e)
    {
        try
        {
            foreach (var f in DroppedFiles(e))
            {
                await _vm.ConvertFileAsync(f);
            }
        }
        catch (Exception ex)
        {
            _vm.StatusBannerMessage = T($"Chưa đổi được tệp kéo thả: {ex.Message}", $"Could not convert dropped file: {ex.Message}");
        }
    }

    private void OnRowMenuClicked(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Parent: ContextMenu { PlacementTarget: Button { Tag: RecordingRow row } } } item)
        {
            return;
        }
        switch (item.Tag)
        {
            case "Rename":
                if (AskName(T("Đổi tên bản thu", "Rename this recording"), row.Title.Replace(':', 'h'), out var name))
                {
                    _vm.RenameRecording(row, name);
                }
                break;
            case "Reveal" when File.Exists(row.Entry.FilePath):
                Try(() => Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{row.Entry.FilePath}\"") { UseShellExecute = true }));
                break;
            case "Delete":
                if (AskDialog.Show(this, T($"Xóa {row.Title}?", $"Delete {row.Title}?"), T("Tệp âm thanh cũng bị xóa khỏi máy.", "The audio file is removed from this computer too."), T("Xóa", "Delete"), T("Giữ lại", "Keep it")))
                {
                    _vm.DeleteRecording(row);
                }
                break;
        }
    }

    private void OnChooseRecordingFolderClicked(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog
        {
            Title = T("Chọn chỗ lưu bản thu", "Choose where recordings go"),
            InitialDirectory = Directory.Exists(_vm.EffectiveRecordingDirectory)
                ? _vm.EffectiveRecordingDirectory
                : Environment.GetFolderPath(Environment.SpecialFolder.MyMusic)
        };
        if (dlg.ShowDialog(this) == true)
        {
            _vm.SetRecordingDirectory(dlg.FolderName);
        }
    }

    private void OnOpenRecordingFolderClicked(object sender, RoutedEventArgs e) => Try(() =>
    {
        Directory.CreateDirectory(_vm.EffectiveRecordingDirectory);
        Process.Start(new ProcessStartInfo(_vm.EffectiveRecordingDirectory) { UseShellExecute = true });
    });

    private void OnRecoverPartialClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: PartialRecordingCandidate cand })
        {
            Try(() => _vm.RecoverPartialFile(cand));
        }
    }

    private void OnDiscardPartialClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: PartialRecordingCandidate cand } &&
            AskDialog.Show(this, T("Bỏ bản thu dở này?", "Discard this unfinished take?"), T("Bỏ rồi thì không cứu lại được nữa.", "It cannot be recovered afterwards."), T("Bỏ đi", "Discard"), T("Giữ lại", "Keep it")))
        {
            _vm.DiscardPartialFile(cand);
        }
    }

    // Cài đặt
    private void OnExportSettingsClicked(object sender, RoutedEventArgs e)
    {
        if (PickTarget(T("Sao lưu cài đặt", "Back up settings"), "JSON (*.json)|*.json", "Voice Studio.json", out var path))
        {
            Try(() => _vm.ExportSettingsToFile(path));
        }
    }

    private void OnImportSettingsClicked(object sender, RoutedEventArgs e)
    {
        if (PickFile(T("Mở bản sao lưu", "Open a backup"), "JSON (*.json)|*.json", out var path))
        {
            Try(() => _vm.ImportSettingsFromFile(path));
        }
    }

    private void OnExportDiagnosticsClicked(object sender, RoutedEventArgs e)
    {
        if (PickTarget(T("Lưu báo cáo lỗi", "Save a problem report"), "Text (*.txt)|*.txt", $"Voice Studio {DateTime.Now:yyyy-MM-dd HHmm}.txt", out var path))
        {
            Try(() =>
            {
                File.WriteAllText(path, _vm.BuildRedactedDiagnosticsText(), new UTF8Encoding(false));
                _vm.StatusBannerMessage = T("Đã lưu báo cáo. Trong đó không có tên thiết bị hay tiếng của bạn.", "Report saved. It holds no device names and none of your audio.");
            });
        }
    }

    private void OnFactoryResetClicked(object sender, RoutedEventArgs e)
    {
        if (AskDialog.Show(this, T("Đặt lại từ đầu?", "Start over?"), T("Mọi cài đặt trở về như lúc mới mở. Giọng đã lưu và bản thu vẫn còn.", "All settings go back to how they came. Your saved voices and recordings stay."), T("Đặt lại", "Start over"), T("Thôi", "Cancel")))
        {
            _vm.FactoryResetSettings();
        }
    }
}
