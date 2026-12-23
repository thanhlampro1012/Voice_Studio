using System.IO;
using System.Windows;
using System.Windows.Controls;
using VoiceStudio.App.Interop;
using VoiceStudio.App.Services;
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
    private AuxiliaryPreviewMonitor? _auxPreview;
    private CableLoopbackProbe? _cableProbe;
    private MainViewModel? _viewModel;
    private TrayIconManager? _trayManager;

    private MenuItem? _trayOpenItem;
    private MenuItem? _trayLiveItem;
    private MenuItem? _trayRecordItem;
    private MenuItem? _trayMuteItem;
    private MenuItem? _trayExitItem;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var smokeExit = e.Args.Any(a => string.Equals(a, "--smoke-exit", StringComparison.OrdinalIgnoreCase));
        var capturePngPath = GetArgValue(e.Args, "--capture-png");
        var isNonInteractive = smokeExit || !string.IsNullOrWhiteSpace(capturePngPath);
        var themeOverride = GetArgValue(e.Args, "--theme");
        var tabOverride = GetArgValue(e.Args, "--tab");
        var loadPracticeDemo = e.Args.Any(a => string.Equals(a, "--load-practice", StringComparison.OrdinalIgnoreCase));
        var hideOnboarding = e.Args.Any(a => string.Equals(a, "--hide-onboarding", StringComparison.OrdinalIgnoreCase));
        var widthOverride = double.TryParse(GetArgValue(e.Args, "--width"), out var wVal) && wVal >= 860 ? wVal : (double?)null;
        var heightOverride = double.TryParse(GetArgValue(e.Args, "--height"), out var hVal) && hVal >= 540 ? hVal : (double?)null;

        _instanceGuard = new SingleInstanceGuard();
        if (!_instanceGuard.TryAcquire())
        {
            if (!isNonInteractive)
            {
                SingleInstanceGuard.TrySignalExistingInstance();
            }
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

        if (!string.IsNullOrWhiteSpace(themeOverride))
        {
            loadOutcome.Settings.Theme = string.Equals(themeOverride, "light", StringComparison.OrdinalIgnoreCase) ? "light" : "dark";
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
        _auxPreview = new AuxiliaryPreviewMonitor(_deviceService, _karaoke, _soundboard, _logger);
        _cableProbe = new CableLoopbackProbe(_deviceService, _logger);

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
            auxPreview: _auxPreview,
            cableProbe: _cableProbe,
            soundStore: new SoundClipStore(),
            skipHardwareProbeForSmokeTest: smokeExit);

        _viewModel.ThemeRequested += ApplyStudioTheme;
        _viewModel.LanguageChanged += _ => UpdateTrayMenuHeaders(_viewModel);

        if (int.TryParse(tabOverride, out var tabIdx) && tabIdx is >= 0 and <= 5)
        {
            _viewModel.SelectedTabIndex = tabIdx;
        }
        if (loadPracticeDemo)
        {
            _viewModel.LoadBuiltInPracticeTrack();
        }
        if (hideOnboarding)
        {
            _viewModel.ShowOnboardingBanner = false;
        }

        var window = new MainWindow(_viewModel, smokeExit, capturePngPath);
        if (widthOverride.HasValue) window.Width = widthOverride.Value;
        if (heightOverride.HasValue) window.Height = heightOverride.Value;
        MainWindow = window;

        if (!isNonInteractive)
        {
            InitializeSystemTray(window, _viewModel);
            _instanceGuard.SecondInstanceSignaled += (_, _) =>
                Dispatcher.BeginInvoke(window.RestoreFromTray);

            void SyncTrayIcon() =>
                Dispatcher.BeginInvoke(() =>
                    _trayManager?.UpdateState(_audioSession.State, _recorder.State, _audioSession.MasterMute));

            _audioSession.StateChanged += (_, _) => SyncTrayIcon();
            _viewModel.PropertyChanged += (_, args) =>
            {
                if (string.IsNullOrEmpty(args.PropertyName) ||
                    args.PropertyName is nameof(MainViewModel.EngineState)
                        or nameof(MainViewModel.IsLive)
                        or nameof(MainViewModel.IsRecording)
                        or nameof(MainViewModel.MasterMute))
                {
                    SyncTrayIcon();
                }
            };
        }

        _logger.Info($"Voice Studio started in OFF state (smokeExit={smokeExit}, theme={loadOutcome.Settings.Theme}, lang={loadOutcome.Settings.Language}).");
        window.Show();
    }

    public void ApplyStudioTheme(string? theme) => Look.ApplyTheme(Resources, theme);

    private void InitializeSystemTray(MainWindow window, MainViewModel vm)
    {
        var menu = new ContextMenu();
        _trayOpenItem = new MenuItem();
        _trayOpenItem.Click += (_, _) => window.RestoreFromTray();

        _trayLiveItem = new MenuItem();
        _trayLiveItem.Click += (_, _) => _ = vm.ToggleLiveAsync();

        _trayRecordItem = new MenuItem();
        _trayRecordItem.Click += (_, _) => _ = vm.ToggleRecordingAsync();

        _trayMuteItem = new MenuItem();
        _trayMuteItem.Click += (_, _) => vm.MasterMute = !vm.MasterMute;

        _trayExitItem = new MenuItem();
        _trayExitItem.Click += (_, _) => window.RequestExplicitExit();

        UpdateTrayMenuHeaders(vm);

        menu.Items.Add(_trayOpenItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(_trayLiveItem);
        menu.Items.Add(_trayRecordItem);
        menu.Items.Add(_trayMuteItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(_trayExitItem);

        _trayManager = new TrayIconManager();
        _trayManager.OpenRequested += (_, _) => Dispatcher.BeginInvoke(window.RestoreFromTray);
        _trayManager.Initialize(menu);
    }

    private void UpdateTrayMenuHeaders(MainViewModel vm)
    {
        if (_trayOpenItem is not null) _trayOpenItem.Header = vm.Strings.TrayOpen;
        if (_trayLiveItem is not null) _trayLiveItem.Header = vm.Strings.TrayToggleLive;
        if (_trayRecordItem is not null) _trayRecordItem.Header = vm.Strings.TrayToggleRecord;
        if (_trayMuteItem is not null) _trayMuteItem.Header = vm.Strings.TrayToggleMute;
        if (_trayExitItem is not null) _trayExitItem.Header = vm.Strings.TrayExit;
    }

    private static string? GetArgValue(string[] args, string flag)
    {
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }
        return null;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            _trayManager?.Dispose();
            _viewModel?.Dispose();
            _auxPreview?.Dispose();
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
