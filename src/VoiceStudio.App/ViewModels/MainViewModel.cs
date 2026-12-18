using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using NAudio.Wave;
using VoiceStudio.App.Services;
using VoiceStudio.Audio;
using VoiceStudio.Core.Audio;
using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Diagnostics;
using VoiceStudio.Core.Interfaces;
using VoiceStudio.Core.Karaoke;
using VoiceStudio.Core.Presets;
using VoiceStudio.Core.Routing;
using VoiceStudio.Storage;

namespace VoiceStudio.App.ViewModels;

public sealed record HotkeyChoice(string Id, string DisplayLabel, HotkeyBinding? Binding)
{
    public override string ToString() => DisplayLabel;
}

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly IAudioDeviceService _deviceService;
    private readonly IAudioSession _audioSession;
    private readonly SoundboardEngine _soundboard;
    private readonly KaraokeBackingEngine _karaoke;
    private readonly WavFileRecorder _recorder;
    private readonly RecordingPreviewPlayer? _previewPlayer;
    private readonly QuickCheckController _quickCheck;
    private readonly AuxiliaryPreviewMonitor? _auxPreview;
    private readonly CableLoopbackProbe? _cableProbe;
    private readonly JsonSettingsStore _settingsStore;
    private readonly JsonPresetStore _presetStore;
    private readonly RecordingIndexStore _recordingIndex;
    private readonly IAppLogger _logger;
    private readonly string _settingsFilePath;

    private AppSettings _settings;
    private PresetDefinition? _selectedPreset;
    private bool _isPresetModified;
    private bool _suppressAutoApply;
    private int _selectedTabIndex;

    // UI Status & Telemetry
    private string _statusBadgeText = "OFF — Tắt";
    private string _statusBadgeTone = "off";
    private string _statusBannerMessage = "Sẵn sàng. Microphone đang TẮT — chỉ kích hoạt khi bạn bấm Bắt đầu Live hoặc Nghe thử A/B.";
    private bool _hasErrorBanner;
    private bool _hasSpeakerWarning;
    private bool _hasBluetoothWarning;
    private bool _showOnboardingBanner;
    private bool _reduceMotion;
    private bool _bypass;

    // Meters & Clip Guard
    private double _inputMeterPercent;
    private double _outputMeterPercent;
    private string _inputMeterText = "-∞ dBFS";
    private string _outputMeterText = "-∞ dBFS";
    private bool _hasClipWarning;
    private string _clipBadgeText = "CLIP (0)";
    private string _diagnosticsLine = "Latency: -- ms | Clip: 0 | Underrun: 0 | Overrun: 0";
    private string _recordingTimerText = "00:00";

    // Singing / LRC
    private LrcDocument _lrcDoc = LrcDocument.Empty;
    private string _karaokeTrackLabel = "Chưa chọn tệp nhạc nền (.wav / .mp3)";
    private string _lrcCurrentLine = "Lời bài hát (.lrc tùy chọn) sẽ hiển thị đồng bộ tại đây";
    private string _lrcNextLine = string.Empty;
    private double _karaokePositionSeconds;
    private double _karaokeDurationSeconds = 1.0;
    private string _karaokeTimeText = "00:00 / 00:00";
    private bool _isUserDraggingSeek;
    private string _pitchNoteDisplay = "Nốt: -- (Chờ giọng hát có thanh)";

    // Soundboard progress
    private double _chimeProgress;
    private double _clapProgress;
    private double _beepProgress;

    // Quick Check A/B overlay state
    private bool _isQuickCheckOpen;
    private bool _isQuickCheckCountdown;
    private int _quickCheckCountdownSec;
    private double _quickCheckProgressSec;
    private string _quickCheckStatusText = string.Empty;
    private CancellationTokenSource? _countdownCts;

    // Virtual cable, Internal Receiver Probe & Hotkey status
    private string _virtualCableSummary = string.Empty;
    private string _cableProbeStatusText = string.Empty;
    private bool _isProbingCable;
    private string _hotkeyStatusText = "Phím tắt toàn cục: Đang tắt.";
    private string _muteHotkeyStatusText = "Phím tắt Tắt tiếng tổng: Đang tắt.";
    private HotkeyChoice? _selectedHotkeyChoice;
    private HotkeyChoice? _selectedMuteHotkeyChoice;
    private string _recordingDiskSpaceText = string.Empty;
    private string _activePreviewBannerText = string.Empty;
    private bool _isBuiltInPracticeLoaded;
    private bool _disposed;

    public MainViewModel(
        IAudioDeviceService deviceService,
        IAudioSession audioSession,
        SoundboardEngine soundboard,
        KaraokeBackingEngine karaoke,
        WavFileRecorder recorder,
        RecordingPreviewPlayer? previewPlayer,
        QuickCheckController quickCheck,
        JsonSettingsStore settingsStore,
        JsonPresetStore presetStore,
        RecordingIndexStore recordingIndex,
        IAppLogger logger,
        AppSettings initialSettings,
        string settingsFilePath,
        AuxiliaryPreviewMonitor? auxPreview = null,
        CableLoopbackProbe? cableProbe = null,
        bool skipHardwareProbeForSmokeTest = false)
    {
        _deviceService = deviceService;
        _audioSession = audioSession;
        _soundboard = soundboard;
        _karaoke = karaoke;
        _recorder = recorder;
        _previewPlayer = previewPlayer;
        _quickCheck = quickCheck;
        _auxPreview = auxPreview;
        _cableProbe = cableProbe;
        _settingsStore = settingsStore;
        _presetStore = presetStore;
        _recordingIndex = recordingIndex;
        _logger = logger;
        _settings = initialSettings;
        _settingsFilePath = settingsFilePath;

        Strings = new AppStrings();
        Strings.SetLanguage(_settings.Language);

        _showOnboardingBanner = !_settings.OnboardingCompleted;
        _reduceMotion = _settings.ReduceMotion ?? !SystemParameters.ClientAreaAnimation;

        HotkeyChoices =
        [
            new("none", "None / Tắt", null),
            new("ctrl_shift_l", "Ctrl + Shift + L", new HotkeyBinding { Modifiers = ["Ctrl", "Shift"], Key = "L" }),
            new("ctrl_alt_v", "Ctrl + Alt + V", new HotkeyBinding { Modifiers = ["Ctrl", "Alt"], Key = "V" }),
            new("f9", "F9", new HotkeyBinding { Modifiers = [], Key = "F9" })
        ];
        MuteHotkeyChoices =
        [
            new("none", "None / Tắt", null),
            new("ctrl_shift_m", "Ctrl + Shift + M", new HotkeyBinding { Modifiers = ["Ctrl", "Shift"], Key = "M" }),
            new("ctrl_alt_m", "Ctrl + Alt + M", new HotkeyBinding { Modifiers = ["Ctrl", "Alt"], Key = "M" }),
            new("f10", "F10", new HotkeyBinding { Modifiers = [], Key = "F10" })
        ];
        _selectedHotkeyChoice = MatchHotkeyChoice(HotkeyChoices, _settings.Hotkey);
        _selectedMuteHotkeyChoice = MatchHotkeyChoice(MuteHotkeyChoices, _settings.MuteHotkey);

        // Wire commands
        ToggleLiveCommand = new RelayCommand(_ => _ = ToggleLiveAsync());
        ToggleMicTestCommand = new RelayCommand(_ => _ = ToggleMicLevelTestAsync());
        ToggleRecordCommand = new RelayCommand(_ => _ = ToggleRecordingAsync());
        ToggleMasterMuteCommand = new RelayCommand(_ => MasterMute = !MasterMute);
        ToggleMicMuteCommand = new RelayCommand(_ => MicMute = !MicMute);
        ToggleBypassCommand = new RelayCommand(_ => Bypass = !Bypass);
        EscapeOverlayCommand = new RelayCommand(_ => { if (IsQuickCheckOpen) CloseQuickCheckPanel(); });
        ResetClipCommand = new RelayCommand(_ => ResetClipIndicator());
        RefreshDevicesCommand = new RelayCommand(_ => RefreshDevicesAndHealth());
        DismissOnboardingCommand = new RelayCommand(_ => CompleteAndDismissOnboarding());

        SelectTab0Command = new RelayCommand(_ => SelectedTabIndex = 0);
        SelectTab1Command = new RelayCommand(_ => SelectedTabIndex = 1);
        SelectTab2Command = new RelayCommand(_ => SelectedTabIndex = 2);
        SelectTab3Command = new RelayCommand(_ => SelectedTabIndex = 3);
        SelectTab4Command = new RelayCommand(_ => SelectedTabIndex = 4);

        ResetAllDspCommand = new RelayCommand(_ => ResetVoiceToCurrentPreset());
        ResetGainCommand = new RelayCommand(_ => InputGainDb = 0.0);
        ResetPitchCommand = new RelayCommand(_ => PitchSemitones = 0.0);
        ResetTimbreCommand = new RelayCommand(_ => { AutoFormantKeep = true; TimbreTiltDb = 0.0; });
        ResetGateCommand = new RelayCommand(_ => GateThresholdDb = -55.0);
        ResetEqCommand = new RelayCommand(_ => { EqLowDb = 0.0; EqMidDb = 0.0; EqHighDb = 0.0; });
        ResetCompCommand = new RelayCommand(_ => { CompressorThresholdDb = -18.0; CompressorRatio = 2.0; });
        ResetEchoCommand = new RelayCommand(_ => { EchoDelayMs = 150.0; EchoFeedback = 0.2; EchoWet = 0.0; });
        ResetReverbCommand = new RelayCommand(_ => ReverbWet = 0.0);

        TriggerChimeCommand = new RelayCommand(_ => TriggerSoundboard(SoundboardSynthesizer.ChimeId));
        TriggerClapCommand = new RelayCommand(_ => TriggerSoundboard(SoundboardSynthesizer.ClapId));
        TriggerBeepCommand = new RelayCommand(_ => TriggerSoundboard(SoundboardSynthesizer.BeepId));
        StopSoundboardCommand = new RelayCommand(_ => StopSoundboardAndCheckPreview());

        KaraokePlayPauseCommand = new RelayCommand(_ => ToggleKaraokePlayPause());
        KaraokeStopCommand = new RelayCommand(_ => StopKaraoke());
        LoadPracticeTrackCommand = new RelayCommand(_ => LoadBuiltInPracticeTrack());

        OpenQuickCheckCommand = new RelayCommand(_ => OpenQuickCheckPanel());
        CloseQuickCheckCommand = new RelayCommand(_ => CloseQuickCheckPanel());
        StartQuickCheckCaptureCommand = new RelayCommand(_ => _ = RunQuickCheckCountdownAndCaptureAsync());
        FinishQuickCheckEarlyCommand = new RelayCommand(_ => FinishQuickCheckEarly());
        PlayQuickCheckDryCommand = new RelayCommand(_ => PlayQuickCheck(wet: false));
        PlayQuickCheckWetCommand = new RelayCommand(_ => PlayQuickCheck(wet: true));
        StopQuickCheckReplayCommand = new RelayCommand(_ => _quickCheck.StopPlaybackOnly());

        AutoSelectVirtualCableCommand = new RelayCommand(_ => AutoSelectDetectedVirtualCable());
        ProbeVirtualCableCommand = new RelayCommand(_ => _ = RunVirtualCableProbeAsync());
        OpenVbCableWebsiteCommand = new RelayCommand(_ => OpenOfficialVbCableUrl());

        if (_audioSession is WasapiAudioSession wasapiSession)
        {
            wasapiSession.AttachAuxiliarySources(_karaoke, _soundboard, _recorder);
            wasapiSession.RuntimeWarning += (_, msg) => DispatchToUi(() => StatusBannerMessage = msg);
        }

        _audioSession.StateChanged += (_, _) => DispatchToUi(SyncEngineStatus);
        _quickCheck.StateChanged += (_, _) => DispatchToUi(SyncQuickCheckStatus);
        if (_previewPlayer is not null)
        {
            _previewPlayer.PlaybackEnded += (_, _) => DispatchToUi(() =>
            {
                ActivePreviewBannerText = string.Empty;
                OnPropertyChanged(nameof(IsPreviewPlaying));
            });
        }
        _karaoke.TrackEnded += (_, _) => DispatchToUi(() =>
        {
            _auxPreview?.StopIfIdle();
            OnPropertyChanged(nameof(KaraokePlayButtonText));
        });

        LoadPresets();
        RefreshLocalizedDefaultLabels();

        if (!skipHardwareProbeForSmokeTest)
        {
            RefreshDevicesAndHealth();
            RefreshRecordingsAndPartials();
        }

        SyncEngineStatus();
    }

    public event Action<string>? ThemeRequested;
    public event Action<string>? LanguageChanged;
    public event Action<HotkeyBinding?>? HotkeyChangeRequested;
    public event Action<HotkeyBinding?>? MuteHotkeyChangeRequested;

    public AppStrings Strings { get; }

    public ObservableCollection<AudioDeviceInfo> CaptureDevices { get; } = [];
    public ObservableCollection<AudioDeviceInfo> RenderDevices { get; } = [];
    public ObservableCollection<PresetDefinition> Presets { get; } = [];
    public ObservableCollection<RecordingEntry> Recordings { get; } = [];
    public ObservableCollection<PartialRecordingCandidate> PartialRecordings { get; } = [];
    public ObservableCollection<HealthCheckItem> HealthItems { get; } = [];
    public ObservableCollection<string> VirtualCableSteps { get; } = [];

    public IReadOnlyList<string> MusicalKeys { get; } = ["C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B"];
    public IReadOnlyList<string> MusicalScales { get; } = ["chromatic", "major", "minor"];
    public IReadOnlyList<string> CharacterModes { get; } = ["normal", "robot", "radio"];
    public IReadOnlyList<string> QualityChoices { get; } = ["balanced", "safe"];
    public IReadOnlyList<string> ThemeChoices { get; } = ["dark", "light"];
    public IReadOnlyList<string> LanguageChoices { get; } = ["vi", "en"];
    public IReadOnlyList<HotkeyChoice> HotkeyChoices { get; }
    public IReadOnlyList<HotkeyChoice> MuteHotkeyChoices { get; }

    // Commands
    public RelayCommand ToggleLiveCommand { get; }
    public RelayCommand ToggleMicTestCommand { get; }
    public RelayCommand ToggleRecordCommand { get; }
    public RelayCommand ToggleMasterMuteCommand { get; }
    public RelayCommand ToggleMicMuteCommand { get; }
    public RelayCommand ToggleBypassCommand { get; }
    public RelayCommand EscapeOverlayCommand { get; }
    public RelayCommand ResetClipCommand { get; }
    public RelayCommand RefreshDevicesCommand { get; }
    public RelayCommand DismissOnboardingCommand { get; }

    public RelayCommand SelectTab0Command { get; }
    public RelayCommand SelectTab1Command { get; }
    public RelayCommand SelectTab2Command { get; }
    public RelayCommand SelectTab3Command { get; }
    public RelayCommand SelectTab4Command { get; }

    public RelayCommand ResetAllDspCommand { get; }
    public RelayCommand ResetGainCommand { get; }
    public RelayCommand ResetPitchCommand { get; }
    public RelayCommand ResetTimbreCommand { get; }
    public RelayCommand ResetGateCommand { get; }
    public RelayCommand ResetEqCommand { get; }
    public RelayCommand ResetCompCommand { get; }
    public RelayCommand ResetEchoCommand { get; }
    public RelayCommand ResetReverbCommand { get; }

    public RelayCommand TriggerChimeCommand { get; }
    public RelayCommand TriggerClapCommand { get; }
    public RelayCommand TriggerBeepCommand { get; }
    public RelayCommand StopSoundboardCommand { get; }

    public RelayCommand KaraokePlayPauseCommand { get; }
    public RelayCommand KaraokeStopCommand { get; }
    public RelayCommand LoadPracticeTrackCommand { get; }

    public RelayCommand OpenQuickCheckCommand { get; }
    public RelayCommand CloseQuickCheckCommand { get; }
    public RelayCommand StartQuickCheckCaptureCommand { get; }
    public RelayCommand FinishQuickCheckEarlyCommand { get; }
    public RelayCommand PlayQuickCheckDryCommand { get; }
    public RelayCommand PlayQuickCheckWetCommand { get; }
    public RelayCommand StopQuickCheckReplayCommand { get; }

    public RelayCommand AutoSelectVirtualCableCommand { get; }
    public RelayCommand ProbeVirtualCableCommand { get; }
    public RelayCommand OpenVbCableWebsiteCommand { get; }

    public int SelectedTabIndex
    {
        get => _selectedTabIndex;
        set => SetProperty(ref _selectedTabIndex, Math.Clamp(value, 0, 4));
    }

    public EngineState EngineState => _audioSession.State;
    public bool IsLive => _audioSession.State == EngineState.Live;
    public bool IsRecording => _recorder.State == RecordState.Recording;
    public bool IsPreviewPlaying => _previewPlayer?.IsPlaying ?? false;
    public string LiveButtonText => IsLive ? Strings.BtnStopLive : Strings.BtnStartLive;
    public string MicTestButtonText => IsLive ? Strings.BtnTestMicStop : Strings.BtnTestMicStart;
    public string RecordButtonText => IsRecording ? Strings.BtnStopRecord : Strings.BtnRecord;

    public string StatusBadgeText
    {
        get => _statusBadgeText;
        private set => SetProperty(ref _statusBadgeText, value);
    }

    public string StatusBadgeTone
    {
        get => _statusBadgeTone;
        private set => SetProperty(ref _statusBadgeTone, value);
    }

    public string StatusBannerMessage
    {
        get => _statusBannerMessage;
        set => SetProperty(ref _statusBannerMessage, value);
    }

    public bool HasErrorBanner
    {
        get => _hasErrorBanner;
        private set => SetProperty(ref _hasErrorBanner, value);
    }

    public bool HasSpeakerWarning
    {
        get => _hasSpeakerWarning;
        private set => SetProperty(ref _hasSpeakerWarning, value);
    }

    public bool HasBluetoothWarning
    {
        get => _hasBluetoothWarning;
        private set => SetProperty(ref _hasBluetoothWarning, value);
    }

    public bool HasClipWarning
    {
        get => _hasClipWarning;
        private set => SetProperty(ref _hasClipWarning, value);
    }

    public string ClipBadgeText
    {
        get => _clipBadgeText;
        private set => SetProperty(ref _clipBadgeText, value);
    }

    public bool ShowOnboardingBanner
    {
        get => _showOnboardingBanner;
        set => SetProperty(ref _showOnboardingBanner, value);
    }

    public bool ReduceMotion
    {
        get => _reduceMotion;
        set
        {
            if (SetProperty(ref _reduceMotion, value))
            {
                _settings.ReduceMotion = value;
                SaveSettingsQuietly();
            }
        }
    }

    public double InputMeterPercent { get => _inputMeterPercent; private set => SetProperty(ref _inputMeterPercent, value); }
    public double OutputMeterPercent { get => _outputMeterPercent; private set => SetProperty(ref _outputMeterPercent, value); }
    public string InputMeterText { get => _inputMeterText; private set => SetProperty(ref _inputMeterText, value); }
    public string OutputMeterText { get => _outputMeterText; private set => SetProperty(ref _outputMeterText, value); }
    public string DiagnosticsLine { get => _diagnosticsLine; private set => SetProperty(ref _diagnosticsLine, value); }
    public string RecordingTimerText { get => _recordingTimerText; private set => SetProperty(ref _recordingTimerText, value); }

    // Device & Route properties (with live hot-rebind V-08!)
    public string? SelectedInputEndpointId
    {
        get => _settings.InputEndpointId;
        set
        {
            if (_settings.InputEndpointId != value)
            {
                _settings.InputEndpointId = value;
                OnPropertyChanged();
                _ = RebindRouteAndRefreshHealthAsync();
            }
        }
    }

    public string? SelectedMonitorEndpointId
    {
        get => _settings.MonitorEndpointId;
        set
        {
            if (_settings.MonitorEndpointId != value)
            {
                _settings.MonitorEndpointId = value;
                OnPropertyChanged();
                _ = RebindRouteAndRefreshHealthAsync();
            }
        }
    }

    public string? SelectedVirtualRenderEndpointId
    {
        get => _settings.VirtualRenderEndpointId;
        set
        {
            if (_settings.VirtualRenderEndpointId != value)
            {
                _settings.VirtualRenderEndpointId = value;
                OnPropertyChanged();
                _ = RebindRouteAndRefreshHealthAsync();
            }
        }
    }

    public bool MonitorEnabled
    {
        get => _settings.MonitorEnabled;
        set
        {
            if (_settings.MonitorEnabled != value)
            {
                _settings.MonitorEnabled = value;
                OnPropertyChanged();
                _ = RebindRouteAndRefreshHealthAsync();
            }
        }
    }

    public bool VirtualRouteEnabled
    {
        get => _settings.VirtualRouteEnabled;
        set
        {
            if (_settings.VirtualRouteEnabled != value)
            {
                _settings.VirtualRouteEnabled = value;
                OnPropertyChanged();
                _ = RebindRouteAndRefreshHealthAsync();
            }
        }
    }

    public bool MasterMute
    {
        get => _audioSession.MasterMute;
        set
        {
            _settings.MasterMute = value;
            _audioSession.SetMasterMute(value);
            _previewPlayer?.SetMuted(value);
            _quickCheck.SetMasterMute(value);
            _auxPreview?.UpdateRouting(_settings);
            OnPropertyChanged();
            SaveSettingsQuietly();
            SyncEngineStatus();
        }
    }

    public bool MicMute
    {
        get => _audioSession.MicMute;
        set
        {
            _audioSession.SetMicMute(value);
            OnPropertyChanged();
        }
    }

    public bool Bypass
    {
        get => _bypass;
        set
        {
            if (SetProperty(ref _bypass, value))
            {
                _audioSession.SetBypass(value);
            }
        }
    }

    public PresetDefinition? SelectedPreset
    {
        get => _selectedPreset;
        set
        {
            if (SetProperty(ref _selectedPreset, value) && value is not null)
            {
                ApplyPresetVoice(value);
            }
        }
    }

    public bool IsPresetModified
    {
        get => _isPresetModified;
        private set => SetProperty(ref _isPresetModified, value);
    }

    public bool CanEditSelectedUserPreset => _selectedPreset is { IsFactory: false };

    // Voice DSP Sliders & Toggles
    public double InputGainDb
    {
        get => _settings.Voice.InputGainDb;
        set { _settings.Voice.InputGainDb = Math.Round(Math.Clamp(value, -24.0, 12.0), 1); OnDspChanged(); }
    }

    public double PitchSemitones
    {
        get => _settings.Voice.PitchSemitones;
        set { _settings.Voice.PitchSemitones = Math.Round(Math.Clamp(value, -12.0, 12.0), 1); OnDspChanged(); }
    }

    public bool GateEnabled
    {
        get => _settings.Voice.GateEnabled;
        set { _settings.Voice.GateEnabled = value; OnDspChanged(); }
    }

    public double GateThresholdDb
    {
        get => _settings.Voice.GateThresholdDb;
        set { _settings.Voice.GateThresholdDb = Math.Round(Math.Clamp(value, -80.0, -20.0), 0); OnDspChanged(); }
    }

    public bool DeEsserEnabled
    {
        get => _settings.Voice.DeEsserEnabled;
        set { _settings.Voice.DeEsserEnabled = value; OnDspChanged(); }
    }

    public bool AutoFormantKeep
    {
        get => _settings.Voice.AutoFormantKeep;
        set { _settings.Voice.AutoFormantKeep = value; OnDspChanged(); }
    }

    public double TimbreTiltDb
    {
        get => _settings.Voice.TimbreTiltDb;
        set { _settings.Voice.TimbreTiltDb = Math.Round(Math.Clamp(value, -6.0, 6.0), 1); OnDspChanged(); }
    }

    public double EqLowDb
    {
        get => _settings.Voice.EqLowDb;
        set { _settings.Voice.EqLowDb = Math.Round(Math.Clamp(value, -12.0, 12.0), 1); OnDspChanged(); }
    }

    public double EqMidDb
    {
        get => _settings.Voice.EqMidDb;
        set { _settings.Voice.EqMidDb = Math.Round(Math.Clamp(value, -12.0, 12.0), 1); OnDspChanged(); }
    }

    public double EqHighDb
    {
        get => _settings.Voice.EqHighDb;
        set { _settings.Voice.EqHighDb = Math.Round(Math.Clamp(value, -12.0, 12.0), 1); OnDspChanged(); }
    }

    public double CompressorThresholdDb
    {
        get => _settings.Voice.CompressorThresholdDb;
        set { _settings.Voice.CompressorThresholdDb = Math.Round(Math.Clamp(value, -40.0, 0.0), 0); OnDspChanged(); }
    }

    public double CompressorRatio
    {
        get => _settings.Voice.CompressorRatio;
        set { _settings.Voice.CompressorRatio = Math.Round(Math.Clamp(value, 1.0, 8.0), 1); OnDspChanged(); }
    }

    public double EchoDelayMs
    {
        get => _settings.Voice.EchoDelayMs;
        set { _settings.Voice.EchoDelayMs = Math.Round(Math.Clamp(value, 50.0, 500.0), 0); OnDspChanged(); }
    }

    public double EchoFeedback
    {
        get => _settings.Voice.EchoFeedback;
        set { _settings.Voice.EchoFeedback = Math.Round(Math.Clamp(value, 0.0, 0.55), 2); OnDspChanged(); }
    }

    public double EchoWet
    {
        get => _settings.Voice.EchoWet;
        set { _settings.Voice.EchoWet = Math.Round(Math.Clamp(value, 0.0, 0.5), 2); OnDspChanged(); }
    }

    public double ReverbWet
    {
        get => _settings.Voice.ReverbWet;
        set { _settings.Voice.ReverbWet = Math.Round(Math.Clamp(value, 0.0, 0.5), 2); OnDspChanged(); }
    }

    public string CharacterMode
    {
        get => _settings.Voice.CharacterMode ?? "normal";
        set { _settings.Voice.CharacterMode = value; OnDspChanged(); }
    }

    // Singing Pitch Correction
    public bool CorrectionEnabled
    {
        get => _settings.Voice.Correction.Enabled;
        set { _settings.Voice.Correction.Enabled = value; OnDspChanged(); }
    }

    public string CorrectionKey
    {
        get => _settings.Voice.Correction.Key;
        set { _settings.Voice.Correction.Key = value; OnDspChanged(); }
    }

    public string CorrectionScale
    {
        get => _settings.Voice.Correction.Scale;
        set { _settings.Voice.Correction.Scale = value; OnDspChanged(); }
    }

    public double CorrectionStrength
    {
        get => _settings.Voice.Correction.Strength;
        set { _settings.Voice.Correction.Strength = Math.Round(Math.Clamp(value, 0.0, 1.0), 2); OnDspChanged(); }
    }

    public double CorrectionRetuneMs
    {
        get => _settings.Voice.Correction.RetuneMs;
        set { _settings.Voice.Correction.RetuneMs = Math.Round(Math.Clamp(value, 30.0, 250.0), 0); OnDspChanged(); }
    }

    public string PitchNoteDisplay { get => _pitchNoteDisplay; private set => SetProperty(ref _pitchNoteDisplay, value); }

    // Routing Volumes & Flags
    public double MonitorVolume
    {
        get => _settings.Routing.MonitorVolume;
        set { _settings.Routing.MonitorVolume = Math.Round(Math.Clamp(value, 0.0, 1.0), 2); ApplyRoutingChange(); }
    }

    public double BackingVolume
    {
        get => _settings.Routing.BackingVolume;
        set { _settings.Routing.BackingVolume = Math.Round(Math.Clamp(value, 0.0, 1.0), 2); ApplyRoutingChange(); }
    }

    public double BoardVolume
    {
        get => _settings.Routing.BoardVolume;
        set { _settings.Routing.BoardVolume = Math.Round(Math.Clamp(value, 0.0, 1.0), 2); ApplyRoutingChange(); }
    }

    public bool BackingToCable
    {
        get => _settings.Routing.BackingToCable;
        set { _settings.Routing.BackingToCable = value; ApplyRoutingChange(); }
    }

    public bool BoardToCable
    {
        get => _settings.Routing.BoardToCable;
        set { _settings.Routing.BoardToCable = value; ApplyRoutingChange(); }
    }

    public bool BackingToRecording
    {
        get => _settings.Routing.BackingToRecording;
        set { _settings.Routing.BackingToRecording = value; ApplyRoutingChange(); }
    }

    public bool BoardToRecording
    {
        get => _settings.Routing.BoardToRecording;
        set { _settings.Routing.BoardToRecording = value; ApplyRoutingChange(); }
    }

    // Karaoke properties
    public string KaraokeTrackLabel { get => _karaokeTrackLabel; private set => SetProperty(ref _karaokeTrackLabel, value); }
    public string KaraokePlayButtonText => _karaoke.IsPlaying
        ? (Strings.IsEnglish ? "⏸ Pause Track" : "⏸ Tạm dừng")
        : (Strings.IsEnglish ? "▶ Play Backing" : "▶ Phát nhạc nền");
    public string LrcCurrentLine { get => _lrcCurrentLine; private set => SetProperty(ref _lrcCurrentLine, value); }
    public string LrcNextLine { get => _lrcNextLine; private set => SetProperty(ref _lrcNextLine, value); }

    public double KaraokePositionSeconds
    {
        get => _karaokePositionSeconds;
        set
        {
            if (SetProperty(ref _karaokePositionSeconds, value) && _isUserDraggingSeek)
            {
                _karaoke.Seek(TimeSpan.FromSeconds(value));
            }
        }
    }

    public double KaraokeDurationSeconds { get => _karaokeDurationSeconds; private set => SetProperty(ref _karaokeDurationSeconds, value); }
    public string KaraokeTimeText { get => _karaokeTimeText; private set => SetProperty(ref _karaokeTimeText, value); }

    public void SetSeekDragState(bool dragging, double? finalValueSeconds = null)
    {
        _isUserDraggingSeek = dragging;
        if (!dragging && finalValueSeconds.HasValue)
        {
            _karaoke.Seek(TimeSpan.FromSeconds(finalValueSeconds.Value));
        }
    }

    public double ChimeProgress { get => _chimeProgress; private set => SetProperty(ref _chimeProgress, value); }
    public double ClapProgress { get => _clapProgress; private set => SetProperty(ref _clapProgress, value); }
    public double BeepProgress { get => _beepProgress; private set => SetProperty(ref _beepProgress, value); }

    // Recordings & Virtual Cable
    public string EffectiveRecordingDirectory =>
        string.IsNullOrWhiteSpace(_settings.RecordingDirectory)
            ? RecordingIndexStore.GetDefaultRecordingDirectory()
            : _settings.RecordingDirectory!;

    public bool HasPartialRecordings => PartialRecordings.Count > 0;
    public bool HasNoRecordings => Recordings.Count == 0;
    public string RecordingDiskSpaceText { get => _recordingDiskSpaceText; private set => SetProperty(ref _recordingDiskSpaceText, value); }
    public string ActivePreviewBannerText { get => _activePreviewBannerText; private set => SetProperty(ref _activePreviewBannerText, value); }
    public bool HasActivePreviewBanner => !string.IsNullOrWhiteSpace(_activePreviewBannerText);
    public string VirtualCableSummary { get => _virtualCableSummary; private set => SetProperty(ref _virtualCableSummary, value); }
    public string CableProbeStatusText { get => _cableProbeStatusText; private set => SetProperty(ref _cableProbeStatusText, value); }
    public bool IsProbingCable { get => _isProbingCable; private set => SetProperty(ref _isProbingCable, value); }

    // Quick Check A/B properties
    public bool IsQuickCheckOpen { get => _isQuickCheckOpen; private set => SetProperty(ref _isQuickCheckOpen, value); }
    public bool IsQuickCheckCapturing => _quickCheck.State == QuickCheckState.Capturing || _isQuickCheckCountdown;
    public bool IsQuickCheckReady => _quickCheck.HasSampleReady && !_isQuickCheckCountdown && _quickCheck.State != QuickCheckState.Capturing;
    public double QuickCheckProgressSec { get => _quickCheckProgressSec; private set => SetProperty(ref _quickCheckProgressSec, value); }
    public string QuickCheckStatusText { get => _quickCheckStatusText; private set => SetProperty(ref _quickCheckStatusText, value); }

    // App Settings Tab
    public string Quality
    {
        get => _settings.Quality;
        set
        {
            if (_settings.Quality != value)
            {
                _settings.Quality = value;
                OnPropertyChanged();
                _ = RebindRouteAndRefreshHealthAsync();
            }
        }
    }

    public string Theme
    {
        get => _settings.Theme;
        set
        {
            if (_settings.Theme != value)
            {
                _settings.Theme = value;
                OnPropertyChanged();
                SaveSettingsQuietly();
                ThemeRequested?.Invoke(value);
            }
        }
    }

    public string Language
    {
        get => _settings.Language;
        set
        {
            if (_settings.Language != value)
            {
                _settings.Language = value;
                Strings.SetLanguage(value);
                OnPropertyChanged();
                OnPropertyChanged(nameof(LiveButtonText));
                OnPropertyChanged(nameof(MicTestButtonText));
                OnPropertyChanged(nameof(RecordButtonText));
                OnPropertyChanged(nameof(KaraokePlayButtonText));
                RefreshLocalizedDefaultLabels();
                RefreshDevicesAndHealth();
                SyncEngineStatus();
                SaveSettingsQuietly();
                LanguageChanged?.Invoke(value);
            }
        }
    }

    public bool MinimizeToTray
    {
        get => _settings.MinimizeToTray;
        set
        {
            _settings.MinimizeToTray = value;
            OnPropertyChanged();
            SaveSettingsQuietly();
        }
    }

    public bool StartWithWindows
    {
        get => _settings.StartWithWindows;
        set
        {
            if (Interop.WindowsStartupManager.TrySetStartup(value, out var err))
            {
                _settings.StartWithWindows = value;
                OnPropertyChanged();
                SaveSettingsQuietly();
            }
            else if (!string.IsNullOrWhiteSpace(err))
            {
                StatusBannerMessage = err;
            }
        }
    }

    public HotkeyChoice? SelectedHotkeyChoice
    {
        get => _selectedHotkeyChoice;
        set
        {
            if (SetProperty(ref _selectedHotkeyChoice, value))
            {
                _settings.Hotkey = value?.Binding;
                SaveSettingsQuietly();
                HotkeyChangeRequested?.Invoke(value?.Binding);
            }
        }
    }

    public string HotkeyStatusText
    {
        get => _hotkeyStatusText;
        set => SetProperty(ref _hotkeyStatusText, value);
    }

    public HotkeyChoice? SelectedMuteHotkeyChoice
    {
        get => _selectedMuteHotkeyChoice;
        set
        {
            if (SetProperty(ref _selectedMuteHotkeyChoice, value))
            {
                _settings.MuteHotkey = value?.Binding;
                SaveSettingsQuietly();
                MuteHotkeyChangeRequested?.Invoke(value?.Binding);
            }
        }
    }

    public string MuteHotkeyStatusText
    {
        get => _muteHotkeyStatusText;
        set => SetProperty(ref _muteHotkeyStatusText, value);
    }

    public string VersionAboutLine =>
        $"Voice Studio {Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion?.Split('+')[0] ?? "0.9.8-rc.3"} · Native .NET 10 LTS WPF x64 · 100% Offline · Zero Cloud · Zero Telemetry · Alt+1..5 Tabs · Ctrl+B Bypass.";

    public AppSettings CurrentSettings => _settings;

    public void PollUiTelemetry()
    {
        if (IsLive)
        {
            var m = _audioSession.CurrentMeter;
            InputMeterPercent = DbToPercent(m.InputPeakDbfs);
            OutputMeterPercent = DbToPercent(m.OutputPeakDbfs);
            InputMeterText = FormatDb(m.InputPeakDbfs);
            OutputMeterText = FormatDb(m.OutputPeakDbfs);
            HasClipWarning = m.ClipCount > 0;
            ClipBadgeText = $"CLIP ({m.ClipCount}) ✕";

            DiagnosticsLine = Strings.IsEnglish
                ? $"Est. Latency: {m.LatencyMs:F0} ms | Mode: {_settings.Quality.ToUpperInvariant()} | Clip: {m.ClipCount} | Underrun: {m.UnderrunCount} | Overrun: {m.OverrunCount}"
                : $"Độ trễ ước tính: {m.LatencyMs:F0} ms | Chế độ: {_settings.Quality.ToUpperInvariant()} | Clip: {m.ClipCount} | Underrun: {m.UnderrunCount} | Overrun: {m.OverrunCount}";

            var pt = _audioSession.CurrentPitch;
            if (pt.IsVoiced)
            {
                PitchNoteDisplay = Strings.IsEnglish
                    ? $"Detected Note: {pt.DetectedNoteName} ({pt.DetectedFrequencyHz:F0} Hz, {pt.CentsError:+0;-0}c) -> Shift {pt.AppliedShiftSemitones:+0.00;-0.00} st"
                    : $"Nốt phát hiện: {pt.DetectedNoteName} ({pt.DetectedFrequencyHz:F0} Hz, {pt.CentsError:+0;-0}c) → Bù {pt.AppliedShiftSemitones:+0.00;-0.00} st";
            }
            else
            {
                PitchNoteDisplay = _settings.Voice.Correction.Enabled
                    ? (Strings.IsEnglish ? "Note: Natural / Unvoiced (Safe Bypass)" : "Nốt: Tự nhiên / Vô thanh (Bypass an toàn)")
                    : (Strings.IsEnglish ? "Pitch Correction: OFF" : "Chỉnh cao độ (Pitch Correction): Đang TẮT");
            }
        }
        else
        {
            _auxPreview?.StopIfIdle();
            HasClipWarning = false;

            if (_quickCheck.State == QuickCheckState.Capturing)
            {
                InputMeterPercent = DbToPercent(_quickCheck.LastInputPeakDbfs);
                InputMeterText = FormatDb(_quickCheck.LastInputPeakDbfs);
                OutputMeterPercent = 0;
                OutputMeterText = "-∞ dBFS";
            }
            else
            {
                InputMeterPercent = 0;
                OutputMeterPercent = 0;
                InputMeterText = "-∞ dBFS";
                OutputMeterText = "-∞ dBFS";
            }
        }

        if (IsRecording)
        {
            var dur = _recorder.RecordedDuration;
            RecordingTimerText = $"{(int)dur.TotalMinutes:D2}:{dur.Seconds:D2}";
        }
        else
        {
            RecordingTimerText = "00:00";
        }

        if (_karaoke.IsLoaded)
        {
            var pos = _karaoke.CurrentPosition;
            var tot = _karaoke.TotalDuration;
            KaraokeDurationSeconds = Math.Max(1.0, tot.TotalSeconds);
            if (!_isUserDraggingSeek)
            {
                _karaokePositionSeconds = pos.TotalSeconds;
                OnPropertyChanged(nameof(KaraokePositionSeconds));
            }
            KaraokeTimeText = $"{FormatTime(pos)} / {FormatTime(tot)}";

            if (_lrcDoc.Lines.Count > 0)
            {
                var lookup = _lrcDoc.GetActiveLineAt(pos);
                LrcCurrentLine = lookup.CurrentLine?.Text ?? "♪ ...";
                LrcNextLine = lookup.NextLine?.Text ?? string.Empty;
            }
        }

        ChimeProgress = _soundboard.GetClipProgress(SoundboardSynthesizer.ChimeId) * 100.0;
        ClapProgress = _soundboard.GetClipProgress(SoundboardSynthesizer.ClapId) * 100.0;
        BeepProgress = _soundboard.GetClipProgress(SoundboardSynthesizer.BeepId) * 100.0;
    }

    public async Task ToggleLiveAsync()
    {
        if (IsLive || _audioSession.State == EngineState.Starting)
        {
            if (IsRecording)
            {
                await StopAndIndexRecordingAsync();
            }
            await _audioSession.StopAsync(CancellationToken.None);
            SyncEngineStatus();
            RefreshDevicesAndHealth();
            return;
        }

        if (IsQuickCheckOpen)
        {
            CloseQuickCheckPanel();
        }
        _previewPlayer?.Stop();
        _auxPreview?.Stop();

        var ok = await _audioSession.StartAsync(_settings, CancellationToken.None);
        SyncEngineStatus();
        RefreshDevicesAndHealth();
        if (ok)
        {
            CompleteAndDismissOnboarding();
        }
    }

    public async Task ToggleMicLevelTestAsync()
    {
        if (IsLive)
        {
            await ToggleLiveAsync();
            return;
        }

        // Start safe meter-only input check (ensures Monitor & Virtual Cable are OFF during onboarding step 2)
        _settings.MonitorEnabled = false;
        _settings.VirtualRouteEnabled = false;
        OnPropertyChanged(nameof(MonitorEnabled));
        OnPropertyChanged(nameof(VirtualRouteEnabled));
        _auxPreview?.Stop();
        await _audioSession.StartAsync(_settings, CancellationToken.None);
        SyncEngineStatus();
        RefreshDevicesAndHealth();
    }

    public async Task ToggleRecordingAsync()
    {
        if (IsRecording)
        {
            await StopAndIndexRecordingAsync();
            SyncEngineStatus();
            return;
        }

        if (!IsLive)
        {
            StatusBannerMessage = Strings.IsEnglish
                ? "Click 'Start Live' first before recording a WAV file."
                : "Hãy bấm 'Bắt đầu Live' trước khi Ghi âm WAV.";
            return;
        }

        try
        {
            await _recorder.StartRecordingAsync(EffectiveRecordingDirectory, WasapiAudioSession.CanonicalSampleRate, 1, CancellationToken.None);
            StatusBannerMessage = Strings.IsEnglish
                ? $"Recording WAV to: {EffectiveRecordingDirectory}"
                : $"Đang ghi âm vào thư mục: {EffectiveRecordingDirectory}";
            SyncEngineStatus();
        }
        catch (Exception ex)
        {
            StatusBannerMessage = Strings.IsEnglish
                ? $"Cannot start recording: {ex.Message}"
                : $"Không thể bắt đầu ghi âm: {ex.Message}";
            HasErrorBanner = true;
        }
    }

    public async Task StopAndIndexRecordingAsync()
    {
        var wavPath = await _recorder.FinalizeAsync(CancellationToken.None);
        if (!string.IsNullOrWhiteSpace(wavPath) && File.Exists(wavPath))
        {
            var info = new FileInfo(wavPath);
            var durationSec = Math.Max(0.1, (info.Length - 44L) / 96000.0);
            var sr = 48000;
            var ch = 1;

            try
            {
                using var wfReader = new WaveFileReader(wavPath);
                durationSec = wfReader.TotalTime.TotalSeconds;
                sr = wfReader.WaveFormat.SampleRate;
                ch = wfReader.WaveFormat.Channels;
            }
            catch (Exception ex)
            {
                _logger.Warn($"Fallback duration calculation for '{info.Name}': {ex.Message}");
            }

            _recordingIndex.AddEntry(new RecordingEntry
            {
                Id = Guid.NewGuid().ToString("D"),
                FilePath = info.FullName,
                FileName = info.Name,
                CreatedAtUtc = DateTimeOffset.UtcNow,
                DurationSeconds = Math.Round(durationSec, 2),
                SizeBytes = info.Length,
                SampleRate = sr,
                Channels = ch
            });
            RefreshRecordingsAndPartials();
            StatusBannerMessage = Strings.IsEnglish
                ? $"Saved WAV recording: {info.Name}"
                : $"Đã lưu bản thu WAV: {info.Name}";
        }
    }

    public void RefreshDevicesAndHealth()
    {
        var captures = _deviceService.EnumerateDevices(AudioDeviceFlow.Capture);
        var renders = _deviceService.EnumerateDevices(AudioDeviceFlow.Render);

        CaptureDevices.Clear();
        foreach (var c in captures) CaptureDevices.Add(c);

        RenderDevices.Clear();
        foreach (var r in renders) RenderDevices.Add(r);

        if (string.IsNullOrWhiteSpace(_settings.InputEndpointId))
        {
            var defMic = captures.FirstOrDefault(c => c.IsDefault && !c.IsLikelyVirtualCable)
                ?? captures.FirstOrDefault(c => !c.IsLikelyVirtualCable);
            if (defMic is not null)
            {
                _settings.InputEndpointId = defMic.EndpointId;
                OnPropertyChanged(nameof(SelectedInputEndpointId));
            }
        }

        if (string.IsNullOrWhiteSpace(_settings.MonitorEndpointId))
        {
            var defHp = renders.FirstOrDefault(r => r.IsDefault && !r.IsLikelyVirtualCable)
                ?? renders.FirstOrDefault(r => !r.IsLikelyVirtualCable);
            if (defHp is not null)
            {
                _settings.MonitorEndpointId = defHp.EndpointId;
                OnPropertyChanged(nameof(SelectedMonitorEndpointId));
            }
        }

        var cableDiag = VirtualCableAdvisor.Inspect(captures, renders);
        VirtualCableSummary = Strings.IsEnglish
            ? (cableDiag.IsVirtualCableDetected
                ? $"Detected Virtual Cable: {cableDiag.RecommendedRenderEndpoint?.FriendlyName}"
                : "No Virtual Audio Cable installed — Local recording, Karaoke, Soundboard, and Quick Check A/B work 100%.")
            : cableDiag.StatusSummaryVi;

        VirtualCableSteps.Clear();
        if (Strings.IsEnglish)
        {
            if (cableDiag.IsVirtualCableDetected)
            {
                var capName = cableDiag.MatchingCaptureEndpoint?.FriendlyName ?? "CABLE Output";
                VirtualCableSteps.Add($"1. Enable 'Virtual Mic Route' above and choose '{cableDiag.RecommendedRenderEndpoint?.FriendlyName}'.");
                VirtualCableSteps.Add($"2. In Discord / Google Meet -> Audio Settings -> pick Microphone '{capName}'.");
                VirtualCableSteps.Add("3. Keep Windows default speakers/mic unchanged, then click Start Live.");
            }
            else
            {
                VirtualCableSteps.Add($"1. To use processed voice in Discord/Meet, download a signed driver from {cableDiag.OfficialVendorUrl}");
                VirtualCableSteps.Add("2. Install per vendor instructions, click Refresh, and select 'CABLE Input'.");
            }
        }
        else
        {
            foreach (var step in cableDiag.SetupStepsVi) VirtualCableSteps.Add(step);
        }

        var health = AudioHealthCheckService.Evaluate(
            _settings,
            captures,
            renders,
            _audioSession.State,
            _audioSession.LastError,
            _audioSession.CurrentMeter,
            _audioSession.NegotiatedInputFormat,
            isEn: Strings.IsEnglish);

        HealthItems.Clear();
        foreach (var item in health.Items) HealthItems.Add(item);

        var inDev = captures.FirstOrDefault(c => c.EndpointId == _settings.InputEndpointId);
        var monDev = renders.FirstOrDefault(r => r.EndpointId == _settings.MonitorEndpointId);
        HasSpeakerWarning = _settings.MonitorEnabled && monDev is { IsLikelySpeaker: true };
        HasBluetoothWarning = (inDev is { IsLikelyBluetooth: true }) || (_settings.MonitorEnabled && monDev is { IsLikelyBluetooth: true });
    }

    public void RefreshRecordingsAndPartials()
    {
        Recordings.Clear();
        foreach (var rec in _recordingIndex.LoadEntries())
        {
            Recordings.Add(rec);
        }

        PartialRecordings.Clear();
        foreach (var part in _recordingIndex.ScanPartialFiles(EffectiveRecordingDirectory))
        {
            PartialRecordings.Add(part);
        }
        OnPropertyChanged(nameof(HasPartialRecordings));
        OnPropertyChanged(nameof(HasNoRecordings));
        OnPropertyChanged(nameof(EffectiveRecordingDirectory));
        UpdateRecordingDiskSpaceLabel();
    }

    private void UpdateRecordingDiskSpaceLabel()
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(EffectiveRecordingDirectory));
            if (!string.IsNullOrWhiteSpace(root))
            {
                var drive = new DriveInfo(root);
                if (drive.IsReady)
                {
                    var freeGiB = drive.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0);
                    RecordingDiskSpaceText = Strings.IsEnglish
                        ? $"Free disk space ({drive.Name.TrimEnd('\\')}): {freeGiB:F1} GiB"
                        : $"Dung lượng trống ({drive.Name.TrimEnd('\\')}): {freeGiB:F1} GiB";
                    return;
                }
            }
        }
        catch (Exception)
        {
            // Ignore unmounted network/removable path errors.
        }
        RecordingDiskSpaceText = string.Empty;
    }

    public void CompleteAndDismissOnboarding()
    {
        ShowOnboardingBanner = false;
        if (!_settings.OnboardingCompleted)
        {
            _settings.OnboardingCompleted = true;
            SaveSettingsQuietly();
        }
    }

    public void ResetClipIndicator()
    {
        _audioSession.ResetClipCounter();
        HasClipWarning = false;
        ClipBadgeText = "CLIP (0)";
    }

    public string BuildRedactedDiagnosticsText()
    {
        var ver = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "0.9.5";
        var cableDiag = VirtualCableAdvisor.Inspect(CaptureDevices, RenderDevices);
        return DiagnosticsReportBuilder.BuildRedactedReport(
            ver,
            _settings,
            _audioSession.State,
            _recorder.State,
            _audioSession.LastError,
            _audioSession.CurrentMeter,
            _audioSession.CurrentPitch,
            _audioSession.NegotiatedInputFormat,
            _audioSession.NegotiatedMonitorFormat,
            _audioSession.NegotiatedCableFormat,
            CaptureDevices.Count,
            RenderDevices.Count,
            cableDiag.IsVirtualCableDetected);
    }

    // Preset Operations
    public void LoadPresets(string? selectId = null)
    {
        var all = _presetStore.LoadAll();
        Presets.Clear();
        foreach (var p in all) Presets.Add(p);

        var targetId = selectId ?? _settings.PresetId;
        var match = Presets.FirstOrDefault(p => string.Equals(p.Id, targetId, StringComparison.OrdinalIgnoreCase))
            ?? Presets.FirstOrDefault();

        _suppressAutoApply = true;
        _selectedPreset = match;
        OnPropertyChanged(nameof(SelectedPreset));
        OnPropertyChanged(nameof(CanEditSelectedUserPreset));
        _suppressAutoApply = false;
    }

    public void SaveNewUserPreset(string name)
    {
        var newPreset = new PresetDefinition(
            Id: Guid.NewGuid().ToString("D"),
            Name: name,
            Description: Strings.IsEnglish ? "User custom preset" : "Preset cá nhân",
            IsFactory: false,
            Voice: _settings.Voice.Clone());

        _presetStore.SaveUserPreset(newPreset);
        _settings.PresetId = newPreset.Id;
        IsPresetModified = false;
        SaveSettingsQuietly();
        LoadPresets(newPreset.Id);
        StatusBannerMessage = Strings.IsEnglish ? $"Saved preset: {newPreset.Name}" : $"Đã lưu Preset mới: {newPreset.Name}";
    }

    public void DuplicateCurrentPreset()
    {
        var baseName = _selectedPreset?.Name ?? "Preset";
        var suffix = Strings.IsEnglish ? " (Copy)" : " (Bản sao)";
        var copyName = $"{baseName}{suffix}";
        if (copyName.Length > 64) copyName = copyName[..64];
        SaveNewUserPreset(copyName);
    }

    public void RenameSelectedUserPreset(string newName)
    {
        if (_selectedPreset is not { IsFactory: false } current) return;

        var updated = current with { Name = newName, Voice = _settings.Voice.Clone() };
        _presetStore.SaveUserPreset(updated);
        IsPresetModified = false;
        LoadPresets(updated.Id);
        StatusBannerMessage = Strings.IsEnglish ? $"Renamed preset to: {newName}" : $"Đã đổi tên Preset thành: {newName}";
    }

    public void DeleteSelectedUserPreset()
    {
        if (_selectedPreset is not { IsFactory: false } current) return;

        if (_presetStore.DeleteUserPreset(current.Id))
        {
            _settings.PresetId = FactoryPresets.CleanId;
            LoadPresets(FactoryPresets.CleanId);
            if (_selectedPreset is not null) ApplyPresetVoice(_selectedPreset);
            StatusBannerMessage = Strings.IsEnglish ? $"Deleted preset: {current.Name}" : $"Đã xóa Preset: {current.Name}";
        }
    }

    public void ImportPresetFile(string filePath)
    {
        var json = File.ReadAllText(filePath);
        var imported = _presetStore.ImportPresetFromJson(json);
        LoadPresets(imported.Id);
        ApplyPresetVoice(imported);
        StatusBannerMessage = Strings.IsEnglish ? $"Imported preset: {imported.Name}" : $"Đã nhập Preset: {imported.Name}";
    }

    public void ExportCurrentPresetFile(string filePath)
    {
        var current = new PresetDefinition(
            Id: _selectedPreset?.Id ?? Guid.NewGuid().ToString("D"),
            Name: _selectedPreset?.Name ?? "Voice Studio Preset",
            Description: _selectedPreset?.Description ?? "Exported Voice Studio Preset",
            IsFactory: false,
            Voice: _settings.Voice.Clone());
        var json = _presetStore.ExportPresetToJson(current);
        File.WriteAllText(filePath, json);
        StatusBannerMessage = Strings.IsEnglish
            ? $"Exported preset to: {Path.GetFileName(filePath)}"
            : $"Đã xuất Preset ra tệp: {Path.GetFileName(filePath)}";
    }

    // Karaoke File Loading
    public void LoadKaraokeTrackFile(string filePath)
    {
        _isBuiltInPracticeLoaded = false;
        if (_karaoke.TryLoadTrack(filePath, out var err))
        {
            KaraokeTrackLabel = $"{_karaoke.LoadedTrackTitle} ({FormatTime(_karaoke.TotalDuration)})";
            KaraokeDurationSeconds = Math.Max(1.0, _karaoke.TotalDuration.TotalSeconds);
            KaraokePositionSeconds = 0;
            KaraokeTimeText = $"00:00 / {FormatTime(_karaoke.TotalDuration)}";

            var siblingLrc = Path.ChangeExtension(filePath, ".lrc");
            if (File.Exists(siblingLrc))
            {
                LoadLrcFile(siblingLrc);
            }
            else
            {
                _lrcDoc = LrcDocument.Empty;
                LrcCurrentLine = Strings.IsEnglish
                    ? "Track loaded. You can optionally load a matching .lrc lyrics file."
                    : "Đã nạp nhạc nền. Bạn có thể nạp thêm tệp lời .lrc tùy chọn.";
                LrcNextLine = string.Empty;
            }
            StatusBannerMessage = Strings.IsEnglish
                ? $"Loaded Karaoke track: {Path.GetFileName(filePath)}"
                : $"Đã nạp nhạc nền Karaoke: {Path.GetFileName(filePath)}";
        }
        else
        {
            StatusBannerMessage = err;
            HasErrorBanner = true;
        }
        OnPropertyChanged(nameof(KaraokePlayButtonText));
    }

    public void LoadBuiltInPracticeTrack()
    {
        var bundle = VocalPracticeTrackSynthesizer.CreateCMajorPracticeBundle();
        var title = Strings.IsEnglish
            ? "Built-in C Major Vocal Practice (C – G – Am – F)"
            : "Nhạc đệm luyện thanh C Major (Đô – Sol – La thứ – Fa)";

        if (_karaoke.TryLoadSynthesizedTrack(title, bundle.Samples48kMono, out var err))
        {
            _isBuiltInPracticeLoaded = true;
            _lrcDoc = Strings.IsEnglish ? bundle.LyricsEn : bundle.LyricsVi;
            KaraokeTrackLabel = $"{_karaoke.LoadedTrackTitle} ({FormatTime(_karaoke.TotalDuration)})";
            KaraokeDurationSeconds = Math.Max(1.0, _karaoke.TotalDuration.TotalSeconds);
            KaraokePositionSeconds = 0;
            KaraokeTimeText = $"00:00 / {FormatTime(_karaoke.TotalDuration)}";
            LrcCurrentLine = _lrcDoc.Lines.FirstOrDefault()?.Text ?? string.Empty;
            LrcNextLine = _lrcDoc.Lines.Skip(1).FirstOrDefault()?.Text ?? string.Empty;
            StatusBannerMessage = Strings.IsEnglish
                ? "Loaded 100% synthesized C Major practice track + synchronized LRC. Tip: set Root Key = C, Scale = major!"
                : "Đã nạp nhạc đệm luyện thanh C Major + lời LRC đồng bộ (100% tổng hợp offline). Gợi ý: chọn Khóa C, thang âm major!";
        }
        else
        {
            StatusBannerMessage = err;
            HasErrorBanner = true;
        }
        OnPropertyChanged(nameof(KaraokePlayButtonText));
    }

    public void LoadLrcFile(string lrcPath)
    {
        try
        {
            _lrcDoc = LrcDocument.LoadFromFile(lrcPath);
            LrcCurrentLine = _lrcDoc.Lines.Count > 0
                ? (Strings.IsEnglish
                    ? $"Lyrics ready ({_lrcDoc.Lines.Count} lines) — Press Play to sync."
                    : $"Đã nạp lời bài hát ({_lrcDoc.Lines.Count} dòng) — Bấm Phát để đồng bộ.")
                : (Strings.IsEnglish ? "No valid timestamps found in LRC." : "Tệp LRC không chứa dòng thời gian hợp lệ.");
            LrcNextLine = _lrcDoc.Lines.FirstOrDefault()?.Text ?? string.Empty;
        }
        catch (Exception ex)
        {
            StatusBannerMessage = Strings.IsEnglish ? $"Cannot load LRC: {ex.Message}" : $"Không thể nạp tệp LRC: {ex.Message}";
        }
    }

    // Recording Management
    public void PlayOrStopRecordingPreview(RecordingEntry entry)
    {
        if (_previewPlayer is null) return;

        if (_previewPlayer.IsPlaying && string.Equals(_previewPlayer.ActiveFilePath, entry.FilePath, StringComparison.OrdinalIgnoreCase))
        {
            _previewPlayer.Stop();
            ActivePreviewBannerText = string.Empty;
            OnPropertyChanged(nameof(HasActivePreviewBanner));
            OnPropertyChanged(nameof(IsPreviewPlaying));
            return;
        }

        if (!_previewPlayer.TryPlay(entry.FilePath, _settings.MonitorEndpointId, MasterMute, _settings.Routing.MonitorVolume))
        {
            ActivePreviewBannerText = string.Empty;
            StatusBannerMessage = Strings.IsEnglish
                ? "Could not play recording. Check your headphone/output device."
                : "Không thể phát bản thu. Vui lòng kiểm tra thiết bị tai nghe/loa.";
        }
        else
        {
            ActivePreviewBannerText = Strings.IsEnglish
                ? $"▶ Previewing on headphones: {entry.FileName}"
                : $"▶ Đang phát thử qua tai nghe: {entry.FileName}";
        }
        OnPropertyChanged(nameof(HasActivePreviewBanner));
        OnPropertyChanged(nameof(IsPreviewPlaying));
    }

    public void DeleteRecordingEntry(RecordingEntry entry)
    {
        if (_recordingIndex.RemoveEntry(entry.Id, deleteFileFromDisk: true))
        {
            RefreshRecordingsAndPartials();
            StatusBannerMessage = Strings.IsEnglish ? $"Deleted recording: {entry.FileName}" : $"Đã xóa bản thu: {entry.FileName}";
        }
    }

    public void RecoverPartialFile(PartialRecordingCandidate candidate)
    {
        var salvaged = WavFileRecorder.SalvagePartialWav(candidate.PartialPath);
        if (salvaged is not null)
        {
            _recordingIndex.AddEntry(salvaged);
            RefreshRecordingsAndPartials();
            StatusBannerMessage = Strings.IsEnglish
                ? $"Recovered WAV recording: {salvaged.FileName}"
                : $"Đã khôi phục thành công bản thu: {salvaged.FileName}";
        }
        else
        {
            StatusBannerMessage = Strings.IsEnglish
                ? "Partial file contained no salvageable PCM audio frames."
                : "Tệp ghi dở không chứa dữ liệu âm thanh PCM hợp lệ để khôi phục.";
        }
    }

    public void DiscardPartialFile(PartialRecordingCandidate candidate)
    {
        WavFileRecorder.DiscardPartialWav(candidate.PartialPath);
        RefreshRecordingsAndPartials();
        StatusBannerMessage = Strings.IsEnglish ? $"Discarded draft: {candidate.FileName}" : $"Đã xóa tệp nháp: {candidate.FileName}";
    }

    public void SetRecordingDirectory(string folderPath)
    {
        _settings.RecordingDirectory = folderPath;
        SaveSettingsQuietly();
        RefreshRecordingsAndPartials();
    }

    public void ExportSettingsToFile(string path)
    {
        _settingsStore.Save(path, _settings);
        StatusBannerMessage = Strings.IsEnglish
            ? $"Backed up settings to: {Path.GetFileName(path)}"
            : $"Đã sao lưu cài đặt ra: {Path.GetFileName(path)}";
    }

    public void ImportSettingsFromFile(string path)
    {
        var outcome = _settingsStore.Load(path);
        if (outcome.LoadedFromDisk)
        {
            _settings = outcome.Settings;
            SaveSettingsQuietly();
            Strings.SetLanguage(_settings.Language);
            ThemeRequested?.Invoke(_settings.Theme);
            LanguageChanged?.Invoke(_settings.Language);
            LoadPresets(_settings.PresetId);
            RefreshDevicesAndHealth();
            OnPropertyChanged(string.Empty);
            StatusBannerMessage = Strings.IsEnglish ? "Settings restored successfully." : "Đã khôi phục cài đặt thành công.";
        }
        else
        {
            StatusBannerMessage = outcome.WarningMessage ?? "Invalid settings JSON.";
        }
    }

    public void FactoryResetSettings()
    {
        _settings = AppSettings.CreateDefault();
        Interop.WindowsStartupManager.TrySetStartup(false, out _);
        SaveSettingsQuietly();
        Strings.SetLanguage(_settings.Language);
        ThemeRequested?.Invoke(_settings.Theme);
        LanguageChanged?.Invoke(_settings.Language);
        HotkeyChangeRequested?.Invoke(null);
        MuteHotkeyChangeRequested?.Invoke(null);
        _selectedHotkeyChoice = HotkeyChoices[0];
        _selectedMuteHotkeyChoice = MuteHotkeyChoices[0];
        _showOnboardingBanner = true;
        LoadPresets(FactoryPresets.CleanId);
        RefreshDevicesAndHealth();
        OnPropertyChanged(string.Empty);
        StatusBannerMessage = Strings.IsEnglish ? "Reset all settings to safe defaults." : "Đã đặt lại toàn bộ cài đặt về mặc định an toàn.";
    }

    // Quick Check A/B Flow
    private void OpenQuickCheckPanel()
    {
        if (IsLive || IsRecording)
        {
            StatusBannerMessage = Strings.IsEnglish
                ? "Stop Live / Recording first before opening Quick Check A/B."
                : "Hãy dừng phiên Live / Ghi âm hiện tại trước khi mở Nghe thử A/B.";
            return;
        }

        _previewPlayer?.Stop();
        _auxPreview?.Stop();
        IsQuickCheckOpen = true;
        QuickCheckProgressSec = 0;
        QuickCheckStatusText = Strings.IsEnglish
            ? "Ready for 10s RAM-only A/B check (Microphone closes immediately before replay)."
            : "Sẵn sàng kiểm tra giọng A/B (tối đa 10 giây trong RAM, tự đóng Mic ngay trước khi phát lại).";
        SyncQuickCheckStatus();
    }

    private void CloseQuickCheckPanel()
    {
        SafeGuard.TryCancel(_countdownCts);
        _isQuickCheckCountdown = false;
        _quickCheck.CancelAndClearRam();
        IsQuickCheckOpen = false;
        SyncQuickCheckStatus();
    }

    private async Task RunQuickCheckCountdownAndCaptureAsync()
    {
        if (IsLive || IsRecording || IsQuickCheckCapturing)
        {
            return;
        }

        SafeGuard.TryDispose(_countdownCts);
        _countdownCts = new CancellationTokenSource();
        var token = _countdownCts.Token;

        try
        {
            _isQuickCheckCountdown = true;
            SyncQuickCheckStatus();

            for (var s = 3; s >= 1; s--)
            {
                _quickCheckCountdownSec = s;
                QuickCheckStatusText = Strings.IsEnglish
                    ? $"Get ready to speak in {_quickCheckCountdownSec}s... (Cancel anytime)"
                    : $"Chuẩn bị nói sau {_quickCheckCountdownSec} giây... (Hủy bất kỳ lúc nào)";
                await Task.Delay(1000, token);
            }

            _isQuickCheckCountdown = false;
            QuickCheckProgressSec = 0;
            SyncQuickCheckStatus();

            var progress = new Progress<double>(sec =>
            {
                QuickCheckProgressSec = Math.Clamp(sec, 0, 10);
                QuickCheckStatusText = Strings.IsEnglish
                    ? $"● Capturing to RAM: {sec:F1} / 10.0s (Mic auto-closes right after)"
                    : $"● Đang thu RAM: {sec:F1} / 10.0 giây (Mic tự đóng ngay khi xong)";
            });

            var ok = await _quickCheck.CaptureTenSecondsAsync(_settings, progress, token);
            if (ok)
            {
                CompleteAndDismissOnboarding();
                QuickCheckStatusText = Strings.IsEnglish
                    ? $"Captured {_quickCheck.CapturedSeconds:F1}s — MIC IS NOW OFF! Put on headphones and click Play A (Dry) or Play B (Wet)."
                    : $"Đã thu xong {_quickCheck.CapturedSeconds:F1}s và ĐÃ TẮT MIC! Đeo tai nghe rồi bấm Nghe bản A (Gốc) hoặc bản B (Đã xử lý).";
            }
            else if (!string.IsNullOrWhiteSpace(_quickCheck.LastErrorMessage))
            {
                QuickCheckStatusText = _quickCheck.LastErrorMessage!;
            }
        }
        catch (OperationCanceledException)
        {
            _isQuickCheckCountdown = false;
            QuickCheckStatusText = Strings.IsEnglish
                ? "Cancelled Quick Check and wiped RAM buffer."
                : "Đã hủy thu thử và xóa sạch bộ đệm RAM.";
        }
        finally
        {
            _isQuickCheckCountdown = false;
            SyncQuickCheckStatus();
        }
    }

    private void FinishQuickCheckEarly()
    {
        if (_isQuickCheckCountdown)
        {
            SafeGuard.TryCancel(_countdownCts);
            return;
        }
        _quickCheck.FinishCaptureEarly();
    }

    private void PlayQuickCheck(bool wet)
    {
        if (!_quickCheck.TryPlaySample(wet, _settings.MonitorEndpointId, _settings.Routing.MonitorVolume, MasterMute, out var err))
        {
            QuickCheckStatusText = err;
        }
        else
        {
            QuickCheckStatusText = wet
                ? (Strings.IsEnglish ? "▶ Playing B — Processed Voice (Wet, loudness-matched)..." : "▶ Đang phát bản B — Giọng Đã Xử Lý (Wet, cân bằng âm lượng)...")
                : (Strings.IsEnglish ? "▶ Playing A — Original Voice (Dry)..." : "▶ Đang phát bản A — Giọng Gốc (Dry)...");
        }
        SyncQuickCheckStatus();
    }

    private void SyncQuickCheckStatus()
    {
        OnPropertyChanged(nameof(IsQuickCheckCapturing));
        OnPropertyChanged(nameof(IsQuickCheckReady));
    }

    private void TriggerSoundboard(string clipId)
    {
        _soundboard.Trigger(clipId);
        if (!IsLive)
        {
            _auxPreview?.EnsureStarted(_settings);
        }
    }

    private void StopSoundboardAndCheckPreview()
    {
        _soundboard.StopAll();
        if (!IsLive)
        {
            _auxPreview?.StopIfIdle();
        }
    }

    private void ToggleKaraokePlayPause()
    {
        if (!_karaoke.IsLoaded)
        {
            StatusBannerMessage = Strings.IsEnglish
                ? "Please open a backing track (.wav or .mp3) first."
                : "Vui lòng chọn tệp nhạc nền (.wav hoặc .mp3) trước.";
            return;
        }

        if (_karaoke.IsPlaying)
        {
            _karaoke.Pause();
            if (!IsLive) _auxPreview?.StopIfIdle();
        }
        else
        {
            _karaoke.Play();
            if (!IsLive) _auxPreview?.EnsureStarted(_settings);
        }
        OnPropertyChanged(nameof(KaraokePlayButtonText));
    }

    private void StopKaraoke()
    {
        _karaoke.Stop();
        KaraokePositionSeconds = 0;
        if (!IsLive) _auxPreview?.StopIfIdle();
        OnPropertyChanged(nameof(KaraokePlayButtonText));
    }

    private void AutoSelectDetectedVirtualCable()
    {
        var diag = VirtualCableAdvisor.Inspect(CaptureDevices, RenderDevices);
        if (diag.RecommendedRenderEndpoint is not null)
        {
            SelectedVirtualRenderEndpointId = diag.RecommendedRenderEndpoint.EndpointId;
            StatusBannerMessage = Strings.IsEnglish
                ? $"Selected Virtual Cable output: {diag.RecommendedRenderEndpoint.FriendlyName}"
                : $"Đã chọn đầu ra Virtual Cable: {diag.RecommendedRenderEndpoint.FriendlyName}";
        }
        else
        {
            StatusBannerMessage = Strings.IsEnglish
                ? "No Virtual Audio Cable detected. Install VB-CABLE and click Refresh."
                : "Chưa tìm thấy Virtual Audio Cable trên máy. Hãy cài đặt VB-CABLE rồi bấm Làm mới.";
        }
    }

    private async Task RunVirtualCableProbeAsync()
    {
        if (_cableProbe is null || IsProbingCable)
        {
            return;
        }

        IsProbingCable = true;
        CableProbeStatusText = Strings.IsEnglish
            ? "Listening to Virtual Cable capture (CABLE Output) for 3.5s..."
            : "Đang lắng nghe đầu thu cáp ảo (CABLE Output) trong 3.5 giây...";

        try
        {
            var res = await _cableProbe.ProbeVirtualCableCaptureAsync(_settings.InputEndpointId, TimeSpan.FromSeconds(3.5), CancellationToken.None);
            CableProbeStatusText = Strings.IsEnglish ? res.MessageEn : res.MessageVi;
        }
        finally
        {
            IsProbingCable = false;
        }
    }

    private void OpenOfficialVbCableUrl()
    {
        try
        {
            Process.Start(new ProcessStartInfo(VirtualCableAdvisor.VbCableOfficialUrl) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _logger.Warn($"Could not open browser URL: {ex.Message}");
        }
    }

    private void ApplyPresetVoice(PresetDefinition preset)
    {
        if (_suppressAutoApply) return;

        _suppressAutoApply = true;
        _settings.PresetId = preset.Id;
        _settings.Voice = preset.Voice.Clone();
        IsPresetModified = false;
        _suppressAutoApply = false;

        RefreshAllVoiceBindings();
        _audioSession.UpdateSettings(_settings);
        ReprocessQuickCheckIfReady();
        SaveSettingsQuietly();
        OnPropertyChanged(nameof(CanEditSelectedUserPreset));
    }

    private void ResetVoiceToCurrentPreset()
    {
        if (_selectedPreset is not null)
        {
            ApplyPresetVoice(_selectedPreset);
            StatusBannerMessage = Strings.IsEnglish
                ? $"Restored preset parameters: {_selectedPreset.Name}"
                : $"Đã khôi phục thông số gốc của Preset: {_selectedPreset.Name}";
        }
    }

    private void OnDspChanged([System.Runtime.CompilerServices.CallerMemberName] string? prop = null)
    {
        OnPropertyChanged(prop);
        if (_suppressAutoApply) return;

        IsPresetModified = true;
        _audioSession.UpdateSettings(_settings);
        ReprocessQuickCheckIfReady();
        SaveSettingsQuietly();
    }

    private void ReprocessQuickCheckIfReady()
    {
        if (_quickCheck.HasSampleReady && _quickCheck.ReprocessWetBuffer(_settings))
        {
            QuickCheckStatusText = Strings.IsEnglish
                ? "Updated Wet (B) in RAM with your new Preset/DSP settings — click Play B to compare!"
                : "Đã cập nhật tức thì bản B (Wet) trong RAM theo Preset/DSP mới — bấm Nghe bản B để so sánh!";
            SyncQuickCheckStatus();
        }
    }

    private void ApplyRoutingChange([System.Runtime.CompilerServices.CallerMemberName] string? prop = null)
    {
        OnPropertyChanged(prop);
        _audioSession.UpdateSettings(_settings);
        _auxPreview?.UpdateRouting(_settings);
        SaveSettingsQuietly();
    }

    private async Task RebindRouteAndRefreshHealthAsync()
    {
        SaveSettingsQuietly();
        await _audioSession.RebindRoutesIfLiveAsync(_settings, CancellationToken.None);
        SyncEngineStatus();
        RefreshDevicesAndHealth();
    }

    private void SaveSettingsQuietly()
    {
        try
        {
            _settingsStore.Save(_settingsFilePath, _settings);
        }
        catch (Exception ex)
        {
            _logger.Warn($"Could not persist settings: {ex.Message}");
        }
    }

    private void RefreshLocalizedDefaultLabels()
    {
        UpdateRecordingDiskSpaceLabel();
        if (_isBuiltInPracticeLoaded)
        {
            var bundle = VocalPracticeTrackSynthesizer.CreateCMajorPracticeBundle();
            _lrcDoc = Strings.IsEnglish ? bundle.LyricsEn : bundle.LyricsVi;
        }
        else if (!_karaoke.IsLoaded)
        {
            KaraokeTrackLabel = Strings.IsEnglish
                ? "No backing track loaded (.wav / .mp3)"
                : "Chưa chọn tệp nhạc nền (.wav / .mp3)";
            LrcCurrentLine = Strings.IsEnglish
                ? "Synchronized lyrics (.lrc optional) will appear here"
                : "Lời bài hát (.lrc tùy chọn) sẽ hiển thị đồng bộ tại đây";
        }

        if (!IsLive)
        {
            PitchNoteDisplay = Strings.IsEnglish
                ? "Note: -- (Waiting for voiced singing)"
                : "Nốt: -- (Chờ giọng hát có thanh)";
        }
    }

    private void RefreshAllVoiceBindings()
    {
        OnPropertyChanged(nameof(InputGainDb));
        OnPropertyChanged(nameof(PitchSemitones));
        OnPropertyChanged(nameof(GateEnabled));
        OnPropertyChanged(nameof(GateThresholdDb));
        OnPropertyChanged(nameof(DeEsserEnabled));
        OnPropertyChanged(nameof(AutoFormantKeep));
        OnPropertyChanged(nameof(TimbreTiltDb));
        OnPropertyChanged(nameof(EqLowDb));
        OnPropertyChanged(nameof(EqMidDb));
        OnPropertyChanged(nameof(EqHighDb));
        OnPropertyChanged(nameof(CompressorThresholdDb));
        OnPropertyChanged(nameof(CompressorRatio));
        OnPropertyChanged(nameof(EchoDelayMs));
        OnPropertyChanged(nameof(EchoFeedback));
        OnPropertyChanged(nameof(EchoWet));
        OnPropertyChanged(nameof(ReverbWet));
        OnPropertyChanged(nameof(CharacterMode));
        OnPropertyChanged(nameof(CorrectionEnabled));
        OnPropertyChanged(nameof(CorrectionKey));
        OnPropertyChanged(nameof(CorrectionScale));
        OnPropertyChanged(nameof(CorrectionStrength));
        OnPropertyChanged(nameof(CorrectionRetuneMs));
    }

    private void SyncEngineStatus()
    {
        var state = _audioSession.State;
        var rec = _recorder.State == RecordState.Recording;
        var muted = _audioSession.MasterMute;
        var en = Strings.IsEnglish;

        StatusBadgeText = state switch
        {
            EngineState.Starting => "STARTING...",
            EngineState.Live when rec && muted => "REC ● (MUTED)",
            EngineState.Live when rec => "LIVE · REC ●",
            EngineState.Live when muted => "LIVE (MUTED)",
            EngineState.Live => en ? "LIVE — Active" : "LIVE — Đang chạy",
            EngineState.Stopping => "STOPPING...",
            EngineState.Error => $"⚠ ERROR ({_audioSession.LastError.ToContractCode()})",
            _ => muted ? "OFF (MUTED)" : (en ? "OFF — Safe" : "OFF — Tắt")
        };

        StatusBadgeTone = state switch
        {
            EngineState.Error => "danger",
            EngineState.Live when rec => "danger",
            EngineState.Live when muted => "muted",
            EngineState.Live => "live",
            _ => muted ? "muted" : "off"
        };

        if (state == EngineState.Error && !string.IsNullOrWhiteSpace(_audioSession.LastErrorMessage))
        {
            StatusBannerMessage = _audioSession.LastErrorMessage!;
            HasErrorBanner = true;
        }
        else
        {
            HasErrorBanner = false;
            if (state == EngineState.Live)
            {
                StatusBannerMessage = rec
                    ? (en ? $"Live & Recording WAV ({EffectiveRecordingDirectory})" : $"Đang Live & Ghi âm WAV ({EffectiveRecordingDirectory})")
                    : (en ? "Live DSP active. Smooth -1 dBFS safety limiter engaged on all routes." : "Đang Live thời gian thực. Mọi đường ra đều có Smooth Limiter bảo vệ -1 dBFS.");
            }
            else if (state == EngineState.Off)
            {
                StatusBannerMessage = en
                    ? "Ready. Microphone is OFF — opens only when you start Live or Quick Check."
                    : "Sẵn sàng. Microphone đang TẮT — chỉ mở khi bạn bấm Bắt đầu Live hoặc Nghe thử A/B.";
            }
        }

        OnPropertyChanged(nameof(EngineState));
        OnPropertyChanged(nameof(IsLive));
        OnPropertyChanged(nameof(IsRecording));
        OnPropertyChanged(nameof(LiveButtonText));
        OnPropertyChanged(nameof(MicTestButtonText));
        OnPropertyChanged(nameof(RecordButtonText));
        OnPropertyChanged(nameof(MasterMute));
    }

    private static HotkeyChoice MatchHotkeyChoice(IReadOnlyList<HotkeyChoice> list, HotkeyBinding? binding)
    {
        if (binding is null || string.IsNullOrWhiteSpace(binding.Key))
        {
            return list[0];
        }

        foreach (var c in list.Skip(1))
        {
            if (c.Binding is not null &&
                string.Equals(c.Binding.Key, binding.Key, StringComparison.OrdinalIgnoreCase) &&
                c.Binding.Modifiers.Length == (binding.Modifiers?.Length ?? 0))
            {
                return c;
            }
        }

        return list[0];
    }

    private static void DispatchToUi(Action action)
    {
        var app = Application.Current;
        if (app?.Dispatcher is { } disp && !disp.CheckAccess())
        {
            disp.BeginInvoke(action);
        }
        else
        {
            action();
        }
    }

    private static double DbToPercent(float dbfs) =>
        (!float.IsFinite(dbfs) || dbfs <= -60f) ? 0.0 : Math.Clamp(((dbfs + 60.0) / 60.0) * 100.0, 0.0, 100.0);

    private static string FormatDb(float dbfs) =>
        (!float.IsFinite(dbfs) || dbfs <= -90f) ? "-∞ dBFS" : $"{dbfs:F1} dBFS";

    private static string FormatTime(TimeSpan ts) =>
        $"{(int)ts.TotalMinutes:D2}:{ts.Seconds:D2}";

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        SafeGuard.TryCancel(_countdownCts);
        SafeGuard.TryDispose(_countdownCts);
    }
}
