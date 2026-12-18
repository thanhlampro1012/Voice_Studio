using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using VoiceStudio.App.Interop;
using VoiceStudio.App.ViewModels;
using VoiceStudio.Audio;
using VoiceStudio.Core.Audio;
using VoiceStudio.Core.Contracts;
using VoiceStudio.Dsp;
using VoiceStudio.Storage;

namespace VoiceStudio.App;

public partial class App : Application
{
    private SingleInstanceGuard? _instanceGuard;
    private RotatingFileLogger? _logger;
    private WasapiDeviceService? _deviceService;
    private VoiceDspGraph? _dspGraph;
    private WasapiAudioSession? _audioSession;
    private SoundboardEngine? _soundboard;
    private KaraokeBackingEngine? _karaoke;
    private WavFileRecorder? _recorder;
    private RecordingPreviewPlayer? _previewPlayer;
    private QuickCheckController? _quickCheck;
    private MainViewModel? _viewModel;
    private TrayIconManager? _trayManager;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var smokeExit = e.Args.Any(a => string.Equals(a, "--smoke-exit", StringComparison.OrdinalIgnoreCase));

        _instanceGuard = new SingleInstanceGuard();
        if (!_instanceGuard.TryAcquire())
        {
            Shutdown(0);
            return;
        }

        _logger = new RotatingFileLogger(RotatingFileLogger.GetDefaultLogDirectory());
        var settingsStore = new JsonSettingsStore();
        var settingsPath = JsonSettingsStore.GetDefaultSettingsPath();
        var loadOutcome = settingsStore.Load(settingsPath);

        if (!string.IsNullOrWhiteSpace(loadOutcome.WarningMessage))
        {
            _logger.Warn(loadOutcome.WarningMessage);
        }

        ApplyStudioTheme(loadOutcome.Settings.Theme);

        var assetsSoundsDir = Path.Combine(AppContext.BaseDirectory, "assets", "sounds");
        _deviceService = new WasapiDeviceService(_logger);
        _dspGraph = new VoiceDspGraph();
        _audioSession = new WasapiAudioSession(_deviceService, _dspGraph, _logger);
        _soundboard = new SoundboardEngine(assetsSoundsDir);
        _karaoke = new KaraokeBackingEngine(_logger);
        _recorder = new WavFileRecorder();
        _previewPlayer = new RecordingPreviewPlayer(_logger);
        _quickCheck = new QuickCheckController(_audioSession.StateMachine, _deviceService, () => new VoiceDspGraph(), _logger);

        var presetStore = new JsonPresetStore(logger: _logger);
        var recordingIndex = new RecordingIndexStore();

        _viewModel = new MainViewModel(
            _deviceService,
            _audioSession,
            _soundboard,
            _karaoke,
            _recorder,
            _previewPlayer,
            _quickCheck,
            settingsStore,
            presetStore,
            recordingIndex,
            _logger,
            loadOutcome.Settings,
            settingsPath,
            skipHardwareProbeForSmokeTest: smokeExit);

        _viewModel.ThemeRequested += ApplyStudioTheme;

        var window = new MainWindow(_viewModel, smokeExit);
        MainWindow = window;

        if (!smokeExit)
        {
            InitializeSystemTray(window, _viewModel);
            _audioSession.StateChanged += (_, _) =>
                Dispatcher.BeginInvoke(() => _trayManager?.UpdateState(_audioSession.State, _recorder.State, _audioSession.MasterMute));
        }

        _logger.Info($"Voice Studio started in OFF state (smokeExit={smokeExit}, theme={loadOutcome.Settings.Theme}, lang={loadOutcome.Settings.Language}).");
        window.Show();
    }

    public void ApplyStudioTheme(string? theme)
    {
        var isLight = string.Equals(theme?.Trim(), "light", StringComparison.OrdinalIgnoreCase);

        if (isLight)
        {
            // Light theme per docs/02_UX.md (#F4F5F6 bg, #20242A text, WCAG AA teal #178273)
            SetBrush("BgPrimaryBrush", 0xF4, 0xF5, 0xF6);
            SetBrush("BgPanelBrush", 0xFF, 0xFF, 0xFF);
            SetBrush("BgInputBrush", 0xEC, 0xEF, 0xF3);
            SetBrush("BorderSubtleBrush", 0xD0, 0xD6, 0xDE);
            SetBrush("TextPrimaryBrush", 0x20, 0x24, 0x2A);
            SetBrush("TextMutedBrush", 0x54, 0x5E, 0x6B);
            SetBrush("AccentTealBrush", 0x17, 0x82, 0x73);
            SetBrush("OnAccentBrush", 0xFF, 0xFF, 0xFF);
            SetBrush("DangerRedBrush", 0xC9, 0x35, 0x2D);
            SetBrush("WarningAmberBrush", 0xB0, 0x78, 0x0F);
            SetBrush("BadgeOffBrush", 0xE2, 0xE6, 0xEC);
        }
        else
        {
            // Dark theme per docs/02_UX.md (#15171A bg, #202328 panel, #E9EDF0 text, #46B9A8 teal)
            SetBrush("BgPrimaryBrush", 0x15, 0x17, 0x1A);
            SetBrush("BgPanelBrush", 0x20, 0x23, 0x28);
            SetBrush("BgInputBrush", 0x28, 0x2C, 0x34);
            SetBrush("BorderSubtleBrush", 0x32, 0x38, 0x42);
            SetBrush("TextPrimaryBrush", 0xE9, 0xED, 0xF0);
            SetBrush("TextMutedBrush", 0xA2, 0xAB, 0xB5);
            SetBrush("AccentTealBrush", 0x46, 0xB9, 0xA8);
            SetBrush("OnAccentBrush", 0x0E, 0x15, 0x14);
            SetBrush("DangerRedBrush", 0xE5, 0x53, 0x4B);
            SetBrush("WarningAmberBrush", 0xE5, 0xA9, 0x3C);
            SetBrush("BadgeOffBrush", 0x2B, 0x30, 0x38);
        }
    }

    private void SetBrush(string key, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        Resources[key] = brush;
    }

    private void InitializeSystemTray(MainWindow window, MainViewModel vm)
    {
        var menu = new ContextMenu();
        var openItem = new MenuItem { Header = "Mở Voice Studio" };
        openItem.Click += (_, _) => window.RestoreFromTray();

        var toggleLiveItem = new MenuItem { Header = "Bắt đầu / Dừng Live" };
        toggleLiveItem.Click += (_, _) => _ = vm.ToggleLiveAsync();

        var muteItem = new MenuItem { Header = "Tắt / Bật tiếng Master" };
        muteItem.Click += (_, _) => vm.MasterMute = !vm.MasterMute;

        var exitItem = new MenuItem { Header = "Thoát hẳn ứng dụng" };
        exitItem.Click += (_, _) => window.RequestExplicitExit();

        menu.Items.Add(openItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(toggleLiveItem);
        menu.Items.Add(muteItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(exitItem);

        _trayManager = new TrayIconManager();
        _trayManager.OpenRequested += (_, _) => Dispatcher.BeginInvoke(window.RestoreFromTray);
        _trayManager.Initialize(menu);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            _trayManager?.Dispose();
            _viewModel?.Dispose();
            _quickCheck?.Dispose();
            _previewPlayer?.Dispose();
            _karaoke?.Dispose();

            if (_recorder is { State: RecordState.Recording })
            {
                _recorder.FinalizeAsync(CancellationToken.None).GetAwaiter().GetResult();
            }
            _recorder?.Dispose();

            _audioSession?.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
            _audioSession?.Dispose();
            _dspGraph?.Dispose();
            _deviceService?.Dispose();
            _logger?.Info("Voice Studio exited cleanly and released all hardware/OS handles.");
        }
        finally
        {
            _instanceGuard?.Dispose();
            base.OnExit(e);
        }
    }
}
