using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using NAudio.Wave;
using VoiceStudio.App.Services;
using VoiceStudio.App.Views;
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

/// <summary>
/// Trạng thái chính: mic, thiết bị, giọng đang chọn, nhạc, ghi âm, cài đặt.
/// Phần nhìn (gương mặt, ô tiếng động, danh sách bản thu, thử giọng) nằm ở MainViewModel.Studio.cs.
/// </summary>
public sealed partial class MainViewModel : ObservableObject, IDisposable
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
    private bool _fillingDevices;
    private int _selectedTabIndex;

    private string _statusBadgeText = string.Empty;
    private string _statusBadgeTone = "off";
    private string _statusBannerMessage = string.Empty;
    private bool _hasErrorBanner;
    private bool _hasSpeakerWarning;
    private bool _hasBluetoothWarning;
    private bool _showOnboardingBanner;
    private bool _reduceMotion;
    private bool _bypass;
    private bool _hasClipWarning;
    private string _clipBadgeText = string.Empty;
    private string _recordingTimerText = "0:00";

    // Nhạc và lời
    private LrcDocument _lrcDoc = LrcDocument.Empty;
    private string _karaokeTrackLabel = string.Empty;
    private string _lrcCurrentLine = string.Empty;
    private string _lrcNextLine = string.Empty;
    private double _karaokePositionSeconds;
    private double _karaokeDurationSeconds = 1.0;
    private string _karaokeTimeText = string.Empty;
    private bool _isUserDraggingSeek;
    private bool _isBuiltInPracticeLoaded;

    // Dây cáp ảo và phím tắt
    private string _virtualCableSummary = string.Empty;
    private bool _hasVirtualCable;
    private string _cableProbeStatusText = string.Empty;
    private bool _isProbingCable;
    private string _hotkeyStatusText = string.Empty;
    private string _muteHotkeyStatusText = string.Empty;
    private HotkeyChoice? _selectedHotkeyChoice;
    private HotkeyChoice? _selectedMuteHotkeyChoice;
    private string _recordingDiskSpaceText = string.Empty;
    private readonly SemaphoreSlim _engineOpGate = new(1, 1);
    private int _padsMutationVersion;
    private EventHandler<string>? _wasapiWarningHandler;
    private EventHandler? _audioStateChangedHandler;
    private EventHandler? _quickCheckStateChangedHandler;
    private EventHandler? _previewEndedHandler;
    private EventHandler? _karaokeEndedHandler;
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
        SoundClipStore? soundStore = null,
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
        _soundStore = soundStore;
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

        HotkeyChoices = BuildHotkeys("L", "V", "F9");
        MuteHotkeyChoices = BuildHotkeys("M", "M", "F10");
        _selectedHotkeyChoice = MatchHotkeyChoice(HotkeyChoices, _settings.Hotkey);
        _selectedMuteHotkeyChoice = MatchHotkeyChoice(MuteHotkeyChoices, _settings.MuteHotkey);

        ToggleLiveCommand = new RelayCommand(_ => _ = ToggleLiveAsync());
        ToggleRecordCommand = new RelayCommand(_ => _ = ToggleRecordingAsync());
        ToggleMasterMuteCommand = new RelayCommand(_ => MasterMute = !MasterMute);
        ToggleBypassCommand = new RelayCommand(_ => Bypass = !Bypass);
        EscapeOverlayCommand = new RelayCommand(_ => { if (IsQuickCheckOpen) CloseQuickCheckPanel(); });
        ResetClipCommand = new RelayCommand(_ => ResetClipIndicator());
        RefreshDevicesCommand = new RelayCommand(_ => RefreshDevicesAndHealth());
        DismissOnboardingCommand = new RelayCommand(_ => CompleteAndDismissOnboarding());
        SelectTabCommand = new RelayCommand(p => { if (int.TryParse(p?.ToString(), out var i)) SelectedTabIndex = i; });
        ResetAllDspCommand = new RelayCommand(_ => ResetVoiceToCurrentPreset());

        TriggerPadCommand = new RelayCommand(p => { if (p is SoundPad pad) TriggerPad(pad); });
        RemovePadCommand = new RelayCommand(p => { if (p is SoundPad pad) RemovePad(pad); });
        StopSoundboardCommand = new RelayCommand(_ => StopSoundboardAndCheckPreview());

        KaraokePlayPauseCommand = new RelayCommand(_ => ToggleKaraokePlayPause());
        KaraokeStopCommand = new RelayCommand(_ => StopKaraoke());
        LoadPracticeTrackCommand = new RelayCommand(_ => LoadBuiltInPracticeTrack());

        OpenQuickCheckCommand = new RelayCommand(_ => OpenQuickCheckPanel());
        TryVoiceCommand = new RelayCommand(_ => TryVoice());
        CloseQuickCheckCommand = new RelayCommand(_ => CloseQuickCheckPanel());
        FinishQuickCheckEarlyCommand = new RelayCommand(_ => FinishQuickCheckEarly());
        PlayQuickCheckDryCommand = new RelayCommand(_ => PlayQuickCheck(wet: false));
        PlayQuickCheckWetCommand = new RelayCommand(_ => PlayQuickCheck(wet: true));

        CancelConvertCommand = new RelayCommand(_ => SafeGuard.TryCancel(_convertCts));

        AutoSelectVirtualCableCommand = new RelayCommand(_ => AutoSelectDetectedVirtualCable());
        ProbeVirtualCableCommand = new RelayCommand(_ => _ = RunVirtualCableProbeAsync());
        OpenVbCableWebsiteCommand = new RelayCommand(_ => OpenOfficialVbCableUrl());

        if (_audioSession is WasapiAudioSession wasapiSession)
        {
            wasapiSession.AttachAuxiliarySources(_karaoke, _soundboard, _recorder);
            _wasapiWarningHandler = (_, msg) => DispatchToUi(() => StatusBannerMessage = msg);
            wasapiSession.RuntimeWarning += _wasapiWarningHandler;
        }

        _audioStateChangedHandler = (_, _) => DispatchToUi(SyncEngineStatus);
        _audioSession.StateChanged += _audioStateChangedHandler;
        _quickCheckStateChangedHandler = (_, _) => DispatchToUi(SyncQuickCheckStatus);
        _quickCheck.StateChanged += _quickCheckStateChangedHandler;
        if (_previewPlayer is not null)
        {
            _previewEndedHandler = (_, _) => DispatchToUi(() => SyncPlayingRow());
            _previewPlayer.PlaybackEnded += _previewEndedHandler;
        }
        _karaokeEndedHandler = (_, _) => DispatchToUi(() =>
        {
            _auxPreview?.StopIfIdle();
            OnPropertyChanged(nameof(IsTrackPlaying));
        });
        _karaoke.TrackEnded += _karaokeEndedHandler;

        LoadPresets();
        LoadPads();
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
    public ObservableCollection<PartialRecordingCandidate> PartialRecordings { get; } = [];
    public ObservableCollection<HealthRow> HealthItems { get; } = [];
    public ObservableCollection<string> VirtualCableSteps { get; } = [];

    public IReadOnlyList<HotkeyChoice> HotkeyChoices { get; }
    public IReadOnlyList<HotkeyChoice> MuteHotkeyChoices { get; }

    public RelayCommand ToggleLiveCommand { get; }
    public RelayCommand ToggleRecordCommand { get; }
    public RelayCommand ToggleMasterMuteCommand { get; }
    public RelayCommand ToggleBypassCommand { get; }
    public RelayCommand EscapeOverlayCommand { get; }
    public RelayCommand ResetClipCommand { get; }
    public RelayCommand RefreshDevicesCommand { get; }
    public RelayCommand DismissOnboardingCommand { get; }
    public RelayCommand SelectTabCommand { get; }
    public RelayCommand ResetAllDspCommand { get; }
    public RelayCommand TriggerPadCommand { get; }
    public RelayCommand RemovePadCommand { get; }
    public RelayCommand StopSoundboardCommand { get; }
    public RelayCommand KaraokePlayPauseCommand { get; }
    public RelayCommand KaraokeStopCommand { get; }
    public RelayCommand LoadPracticeTrackCommand { get; }
    public RelayCommand OpenQuickCheckCommand { get; }
    public RelayCommand TryVoiceCommand { get; }
    public RelayCommand CloseQuickCheckCommand { get; }
    public RelayCommand FinishQuickCheckEarlyCommand { get; }
    public RelayCommand PlayQuickCheckDryCommand { get; }
    public RelayCommand PlayQuickCheckWetCommand { get; }
    public RelayCommand CancelConvertCommand { get; }
    public RelayCommand AutoSelectVirtualCableCommand { get; }
    public RelayCommand ProbeVirtualCableCommand { get; }
    public RelayCommand OpenVbCableWebsiteCommand { get; }

    private string T(string vi, string en) => Strings.IsEnglish ? en : vi;

    public int SelectedTabIndex
    {
        get => _selectedTabIndex;
        set
        {
            if (SetProperty(ref _selectedTabIndex, Math.Clamp(value, 0, 5)))
            {
                OnTabChanged();
            }
        }
    }

    public EngineState EngineState => _audioSession.State;
    public bool IsLive => _audioSession.State == EngineState.Live;
    public bool IsRecording => _recorder.State == RecordState.Recording;
    public string LiveButtonText => IsLive ? Strings.BtnStopLive : Strings.BtnStartLive;
    public string RecordButtonText => IsRecording ? $"{Strings.BtnStopRecord} {RecordingTimerText}" : Strings.BtnRecord;
    public string WindowTitle => IsRecording ? T("Voice Studio: đang ghi", "Voice Studio: recording")
        : IsLive ? T("Voice Studio: mic đang bật", "Voice Studio: mic is on") : "Voice Studio";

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

    public string RecordingTimerText
    {
        get => _recordingTimerText;
        private set
        {
            if (SetProperty(ref _recordingTimerText, value))
            {
                OnPropertyChanged(nameof(RecordButtonText));
            }
        }
    }

    // Device & Route properties (with live hot-rebind V-08!)
    public string? SelectedInputEndpointId
    {
        get => _settings.InputEndpointId;
        set
        {
            if (!_fillingDevices && _settings.InputEndpointId != value)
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
            if (!_fillingDevices && _settings.MonitorEndpointId != value)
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
            if (!_fillingDevices && _settings.VirtualRenderEndpointId != value)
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
                RefreshStageCaption();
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

    public bool Bypass
    {
        get => _bypass;
        set
        {
            if (SetProperty(ref _bypass, value))
            {
                _audioSession.SetBypass(value);
                RefreshStageCaption();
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
                ReplayTryIfReady();
            }
        }
    }

    public bool IsPresetModified
    {
        get => _isPresetModified;
        private set
        {
            if (SetProperty(ref _isPresetModified, value))
            {
                OnPropertyChanged(nameof(CurrentDescription));
            }
        }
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
        set { if (value is not null) { _settings.Voice.CharacterMode = value; OnDspChanged(); } }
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
        set { if (value is not null) { _settings.Voice.Correction.Key = value; OnDspChanged(); } }
    }

    public string CorrectionScale
    {
        get => _settings.Voice.Correction.Scale;
        set { if (value is not null) { _settings.Voice.Correction.Scale = value; OnDspChanged(); } }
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

    // Nhạc
    public bool IsTrackLoaded => _karaoke.IsLoaded;
    public bool IsTrackPlaying => _karaoke.IsPlaying;
    public string KaraokeTrackLabel { get => _karaokeTrackLabel; private set => SetProperty(ref _karaokeTrackLabel, value); }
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

    public string EffectiveRecordingDirectory =>
        string.IsNullOrWhiteSpace(_settings.RecordingDirectory)
            ? RecordingIndexStore.GetDefaultRecordingDirectory()
            : _settings.RecordingDirectory!;

    public bool HasPartialRecordings => PartialRecordings.Count > 0;
    public string RecordingDiskSpaceText { get => _recordingDiskSpaceText; private set => SetProperty(ref _recordingDiskSpaceText, value); }
    public string VirtualCableSummary { get => _virtualCableSummary; private set => SetProperty(ref _virtualCableSummary, value); }
    public bool HasVirtualCable { get => _hasVirtualCable; private set => SetProperty(ref _hasVirtualCable, value); }
    public string CableProbeStatusText { get => _cableProbeStatusText; private set => SetProperty(ref _cableProbeStatusText, value); }
    public bool IsProbingCable { get => _isProbingCable; private set => SetProperty(ref _isProbingCable, value); }

    public string Quality
    {
        get => _settings.Quality;
        set
        {
            if (value is not null && _settings.Quality != value)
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
            if (value is not null && _settings.Theme != value)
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
            if (value is not null && _settings.Language != value)
            {
                _settings.Language = value;
                Strings.SetLanguage(value);
                RefreshLocalizedDefaultLabels();
                RefreshDevicesAndHealth();
                RefreshRecordingsAndPartials();
                RebuildVoices();
                LoadPads();
                SyncEngineStatus();
                OnPropertyChanged(string.Empty);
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
        $"Voice Studio {Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion?.Split('+')[0] ?? "1.0.0"}";

    public AppSettings CurrentSettings => _settings;

    public void PollUiTelemetry()
    {
        if (IsLive)
        {
            var m = _audioSession.CurrentMeter;
            FaceLevel = ToMouth(m.OutputPeakDbfs);
            ClipBadgeText = m.ClipCount > 0 ? T($"Nói hơi to, đã ghìm {m.ClipCount} lần. Lùi mic ra một chút.", $"A bit loud, held back {m.ClipCount} times. Move the mic away a little.") : string.Empty;
            HasClipWarning = m.ClipCount > 0;
            PollPitch();
        }
        else
        {
            _auxPreview?.StopIfIdle();
            HasClipWarning = false;
            FaceLevel = _quickCheck.State switch
            {
                QuickCheckState.Capturing => ToMouth(_quickCheck.LastInputPeakDbfs),
                QuickCheckState.PlayingDry or QuickCheckState.PlayingWet => Math.Min(1, _quickCheck.ReplayLevel * 1.7),
                _ => PlayingRowLevel()
            };
        }

        if (IsRecording)
        {
            RecordingTimerText = FormatTime(_recorder.RecordedDuration);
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
            KaraokeTimeText = T($"{FormatTime(pos)} trên {FormatTime(tot)}", $"{FormatTime(pos)} of {FormatTime(tot)}");

            if (_lrcDoc.Lines.Count > 0)
            {
                var lookup = _lrcDoc.GetActiveLineAt(pos);
                LrcCurrentLine = lookup.CurrentLine?.Text ?? T("Chuẩn bị…", "Get ready…");
                LrcNextLine = lookup.NextLine?.Text ?? string.Empty;
            }
        }

        foreach (var pad in Pads)
        {
            pad.Progress = _soundboard.GetClipProgress(pad.Id);
        }
        SyncPlayingRow();
    }

    private async Task RunEngineOpSerializedAsync(Func<Task> op)
    {
        if (_disposed)
        {
            return;
        }
        var entered = false;
        try
        {
            await _engineOpGate.WaitAsync();
            entered = true;
            if (_disposed)
            {
                return;
            }
            await op();
        }
        catch (ObjectDisposedException)
        {
            // ViewModel đã đóng trong lúc chờ khóa thao tác âm thanh.
        }
        catch (Exception ex)
        {
            if (!_disposed)
            {
                StatusBannerMessage = T($"Lỗi thao tác âm thanh: {ex.Message}", $"Audio operation failed: {ex.Message}");
                HasErrorBanner = true;
            }
        }
        finally
        {
            if (entered)
            {
                try { _engineOpGate.Release(); } catch (ObjectDisposedException) { }
            }
        }
    }

    public Task ToggleLiveAsync() => RunEngineOpSerializedAsync(ToggleLiveCoreAsync);

    private async Task ToggleLiveCoreAsync()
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

    public Task ToggleRecordingAsync() => RunEngineOpSerializedAsync(async () =>
    {
        if (IsRecording)
        {
            await StopAndIndexRecordingAsync();
            SyncEngineStatus();
            return;
        }

        if (!IsLive)
        {
            // Bấm Ghi âm nghĩa là muốn thu ngay, nên bật mic luôn thay vì bắt bấm hai lần.
            await ToggleLiveCoreAsync();
            if (!IsLive)
            {
                return;
            }
        }

        try
        {
            RecordingTimerText = "0:00";
            await _recorder.StartRecordingAsync(EffectiveRecordingDirectory, WasapiAudioSession.CanonicalSampleRate, 1, CancellationToken.None);
            SyncEngineStatus();
        }
        catch (Exception ex)
        {
            StatusBannerMessage = T($"Chưa ghi được: {ex.Message}", $"Could not record: {ex.Message}");
            HasErrorBanner = true;
        }
    });

    public async Task StopAndIndexRecordingAsync()
    {
        var wavPath = await _recorder.FinalizeAsync(CancellationToken.None);
        if (!string.IsNullOrWhiteSpace(wavPath) && File.Exists(wavPath))
        {
            var entry = IndexWav(wavPath);
            StatusBannerMessage = T($"Đã lưu {RecordingRow.TitleOf(entry, false)}.", $"Saved {RecordingRow.TitleOf(entry, true)}.");
        }
    }

    private RecordingEntry IndexWav(string wavPath)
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

        var entry = new RecordingEntry
        {
            Id = Guid.NewGuid().ToString("D"),
            FilePath = info.FullName,
            FileName = info.Name,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            DurationSeconds = Math.Round(durationSec, 2),
            SizeBytes = info.Length,
            SampleRate = sr,
            Channels = ch
        };
        _recordingIndex.AddEntry(entry);
        RefreshRecordingsAndPartials();
        return entry;
    }

    public void RefreshDevicesAndHealth()
    {
        var captures = _deviceService.EnumerateDevices(AudioDeviceFlow.Capture);
        var renders = _deviceService.EnumerateDevices(AudioDeviceFlow.Render);

        // Hộp chọn trả về "không chọn gì" khi danh sách bị làm trống. Bỏ qua lúc đó, nếu không máy sẽ quên thiết bị người dùng đã chọn.
        _fillingDevices = true;
        Refill(CaptureDevices, captures);
        Refill(RenderDevices, renders);
        _fillingDevices = false;
        OnPropertyChanged(nameof(SelectedInputEndpointId));
        OnPropertyChanged(nameof(SelectedMonitorEndpointId));
        OnPropertyChanged(nameof(SelectedVirtualRenderEndpointId));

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
        HasVirtualCable = cableDiag.IsVirtualCableDetected;
        if (string.IsNullOrWhiteSpace(_settings.VirtualRenderEndpointId) && cableDiag.RecommendedRenderEndpoint is { } cable)
        {
            _settings.VirtualRenderEndpointId = cable.EndpointId;
            OnPropertyChanged(nameof(SelectedVirtualRenderEndpointId));
        }
        VirtualCableSummary = Strings.IsEnglish
            ? (cableDiag.IsVirtualCableDetected
                ? $"Found a virtual cable: {cableDiag.RecommendedRenderEndpoint?.FriendlyName}"
                : "There is no virtual cable on this computer yet.")
            : cableDiag.StatusSummaryVi;

        VirtualCableSteps.Clear();
        string[] english = cableDiag.IsVirtualCableDetected
            ?
            [
                "Turn on Send my voice to the call above.",
                $"In Discord, Meet or Zoom, open the audio settings and pick {cableDiag.MatchingCaptureEndpoint?.FriendlyName ?? "CABLE Output"} as the microphone.",
                "Leave the default Windows speakers and mic as they are.",
                "Press Turn mic on and say something."
            ]
            :
            [
                "Get VB-CABLE for free from the people who make it. It is separate software and does not come with Voice Studio.",
                "Unzip it, install it, and restart if it asks.",
                "Open Voice Studio again and come back to this page. The rest will be here."
            ];
        foreach (var step in Strings.IsEnglish ? english : cableDiag.SetupStepsVi)
        {
            VirtualCableSteps.Add(step);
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
        foreach (var item in health.Items)
        {
            HealthItems.Add(new HealthRow(item.GetTitle(Strings.IsEnglish), item.GetStatus(Strings.IsEnglish), item.GetGuidance(Strings.IsEnglish), item.Severity));
        }

        var inDev = captures.FirstOrDefault(c => c.EndpointId == _settings.InputEndpointId);
        var monDev = renders.FirstOrDefault(r => r.EndpointId == _settings.MonitorEndpointId);
        HasSpeakerWarning = _settings.MonitorEnabled && monDev is { IsLikelySpeaker: true };
        HasBluetoothWarning = (inDev is { IsLikelyBluetooth: true }) || (_settings.MonitorEnabled && monDev is { IsLikelyBluetooth: true });
        RefreshStageCaption();
    }

    private static void Refill(ObservableCollection<AudioDeviceInfo> target, IReadOnlyList<AudioDeviceInfo> source)
    {
        if (target.SequenceEqual(source))
        {
            return;
        }
        target.Clear();
        foreach (var device in source)
        {
            target.Add(device);
        }
    }

    public void RefreshRecordingsAndPartials()
    {
        RebuildRows();

        PartialRecordings.Clear();
        foreach (var part in _recordingIndex.ScanPartialFiles(EffectiveRecordingDirectory))
        {
            PartialRecordings.Add(part);
        }
        OnPropertyChanged(nameof(HasPartialRecordings));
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
                    // 48 kHz, 16-bit, một kênh: khoảng 5,5 MB mỗi phút.
                    var hours = drive.AvailableFreeSpace / (96000.0 * 3600.0);
                    RecordingDiskSpaceText = hours > 99
                        ? T("Ổ đĩa còn chỗ cho hơn 99 giờ thu.", "Room for more than 99 hours of recording.")
                        : T($"Ổ đĩa còn chỗ cho khoảng {hours:0.#} giờ thu.", $"Room for about {hours:0.#} hours of recording.");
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
        ClipBadgeText = string.Empty;
        RefreshStageCaption();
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

    // Giọng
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
        RebuildVoices();
        OnPropertyChanged(nameof(SelectedPreset));
        OnPropertyChanged(nameof(CanEditSelectedUserPreset));
        _suppressAutoApply = false;
    }

    public void SaveNewUserPreset(string name)
    {
        var newPreset = new PresetDefinition(
            Id: Guid.NewGuid().ToString("D"),
            Name: name,
            Description: T("Giọng bạn tự làm.", "A voice you made."),
            IsFactory: false,
            Voice: _settings.Voice.Clone());

        _presetStore.SaveUserPreset(newPreset);
        _settings.PresetId = newPreset.Id;
        IsPresetModified = false;
        SaveSettingsQuietly();
        LoadPresets(newPreset.Id);
        StatusBannerMessage = T($"Đã lưu giọng {newPreset.Name}.", $"Saved {newPreset.Name}.");
    }

    public void DuplicateCurrentPreset()
    {
        var copyName = $"{CurrentName}{T(" (bản sao)", " (copy)")}";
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
    }

    public void DeleteSelectedUserPreset()
    {
        if (_selectedPreset is not { IsFactory: false } current) return;

        if (_presetStore.DeleteUserPreset(current.Id))
        {
            _settings.PresetId = FactoryPresets.CleanId;
            LoadPresets(FactoryPresets.CleanId);
            if (_selectedPreset is not null) ApplyPresetVoice(_selectedPreset);
            StatusBannerMessage = T($"Đã xóa giọng {current.Name}.", $"Deleted {current.Name}.");
        }
    }

    public void ImportPresetFile(string filePath)
    {
        var json = File.ReadAllText(filePath);
        var imported = _presetStore.ImportPresetFromJson(json);
        LoadPresets(imported.Id);
        ApplyPresetVoice(imported);
        StatusBannerMessage = T($"Đã thêm giọng {imported.Name}.", $"Added {imported.Name}.");
    }

    public void ExportCurrentPresetFile(string filePath)
    {
        var current = new PresetDefinition(
            Id: _selectedPreset?.Id ?? Guid.NewGuid().ToString("D"),
            Name: _selectedPreset?.Name ?? "Voice Studio",
            Description: _selectedPreset?.Description ?? string.Empty,
            IsFactory: false,
            Voice: _settings.Voice.Clone());
        File.WriteAllText(filePath, _presetStore.ExportPresetToJson(current));
        StatusBannerMessage = T($"Đã lưu giọng ra tệp {Path.GetFileName(filePath)}.", $"Saved the voice to {Path.GetFileName(filePath)}.");
    }

    // Nhạc và lời
    public void LoadKaraokeTrackFile(string filePath)
    {
        if (!_karaoke.TryLoadTrack(filePath, out var err))
        {
            StatusBannerMessage = err;
            return;
        }

        _isBuiltInPracticeLoaded = false;
        _lrcDoc = LrcDocument.Empty;
        LrcCurrentLine = T("Bài này chưa có lời. Bấm Mở lời nếu bạn có tệp LRC.", "No lyrics for this one. Press Open lyrics if you have an LRC file.");
        LrcNextLine = string.Empty;
        AfterTrackLoaded();

        var siblingLrc = Path.ChangeExtension(filePath, ".lrc");
        if (File.Exists(siblingLrc))
        {
            LoadLrcFile(siblingLrc);
        }
    }

    public void LoadBuiltInPracticeTrack()
    {
        var bundle = VocalPracticeTrackSynthesizer.CreateCMajorPracticeBundle();
        if (!_karaoke.TryLoadSynthesizedTrack(T("Nhạc tập hát, tông Đô trưởng", "Practice tune in C major"), bundle.Samples48kMono, out var err))
        {
            StatusBannerMessage = err;
            return;
        }

        _isBuiltInPracticeLoaded = true;
        _lrcDoc = Strings.IsEnglish ? bundle.LyricsEn : bundle.LyricsVi;
        LrcCurrentLine = _lrcDoc.Lines.FirstOrDefault()?.Text ?? string.Empty;
        LrcNextLine = _lrcDoc.Lines.Skip(1).FirstOrDefault()?.Text ?? string.Empty;
        // Nhạc tập ở Đô trưởng nên dòng kẻ nốt cũng chuyển theo luôn.
        CorrectionKey = "C";
        CorrectionScale = "major";
        AfterTrackLoaded();
    }

    private void AfterTrackLoaded()
    {
        KaraokeTrackLabel = _karaoke.LoadedTrackTitle ?? string.Empty;
        KaraokeDurationSeconds = Math.Max(1.0, _karaoke.TotalDuration.TotalSeconds);
        KaraokePositionSeconds = 0;
        KaraokeTimeText = FormatTime(_karaoke.TotalDuration);
        ResetSingingScore();
        OnPropertyChanged(nameof(IsTrackLoaded));
        OnPropertyChanged(nameof(IsTrackPlaying));
    }

    public void LoadLrcFile(string lrcPath)
    {
        try
        {
            var doc = LrcDocument.LoadFromFile(lrcPath);
            if (doc.Lines.Count == 0)
            {
                StatusBannerMessage = T("Tệp này không có mốc thời gian nên không chạy theo nhạc được.", "This file has no timings, so it cannot follow the music.");
                return;
            }
            _lrcDoc = doc;
            LrcCurrentLine = doc.Lines[0].Text;
            LrcNextLine = doc.Lines.Skip(1).FirstOrDefault()?.Text ?? string.Empty;
        }
        catch (Exception ex)
        {
            StatusBannerMessage = T($"Không mở được lời: {ex.Message}", $"Could not open the lyrics: {ex.Message}");
        }
    }

    public void RecoverPartialFile(PartialRecordingCandidate candidate)
    {
        var salvaged = WavFileRecorder.SalvagePartialWav(candidate.PartialPath);
        if (salvaged is not null)
        {
            _recordingIndex.AddEntry(salvaged);
            RefreshRecordingsAndPartials();
            StatusBannerMessage = T("Đã cứu được bản thu dở.", "The unfinished take is back.");
        }
        else
        {
            StatusBannerMessage = T("Bản dở này chưa kịp thu được tiếng nào.", "Nothing had been recorded in that one yet.");
        }
    }

    public void DiscardPartialFile(PartialRecordingCandidate candidate)
    {
        WavFileRecorder.DiscardPartialWav(candidate.PartialPath);
        RefreshRecordingsAndPartials();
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
        StatusBannerMessage = T($"Đã sao lưu vào {Path.GetFileName(path)}.", $"Backed up to {Path.GetFileName(path)}.");
    }

    public void ImportSettingsFromFile(string path)
    {
        var outcome = _settingsStore.Load(path);
        if (!outcome.LoadedFromDisk)
        {
            StatusBannerMessage = outcome.WarningMessage ?? T("Tệp này không phải bản sao lưu của Voice Studio.", "This is not a Voice Studio backup.");
            return;
        }

        _settings = outcome.Settings;
        AfterSettingsReplaced();
        _selectedHotkeyChoice = MatchHotkeyChoice(HotkeyChoices, _settings.Hotkey);
        _selectedMuteHotkeyChoice = MatchHotkeyChoice(MuteHotkeyChoices, _settings.MuteHotkey);
        HotkeyChangeRequested?.Invoke(_settings.Hotkey);
        MuteHotkeyChangeRequested?.Invoke(_settings.MuteHotkey);
        OnPropertyChanged(string.Empty);
        StatusBannerMessage = T("Đã mở bản sao lưu.", "Backup opened.");
    }

    public void FactoryResetSettings()
    {
        _settings = AppSettings.CreateDefault();
        Interop.WindowsStartupManager.TrySetStartup(false, out _);
        HotkeyChangeRequested?.Invoke(null);
        MuteHotkeyChangeRequested?.Invoke(null);
        _selectedHotkeyChoice = HotkeyChoices[0];
        _selectedMuteHotkeyChoice = MuteHotkeyChoices[0];
        _showOnboardingBanner = true;
        AfterSettingsReplaced();
        OnPropertyChanged(string.Empty);
        StatusBannerMessage = T("Đã đặt lại từ đầu. Giọng đã lưu và bản thu vẫn còn.", "Started over. Your saved voices and recordings are still here.");
    }

    private void AfterSettingsReplaced()
    {
        SaveSettingsQuietly();
        Strings.SetLanguage(_settings.Language);
        ThemeRequested?.Invoke(_settings.Theme);
        LanguageChanged?.Invoke(_settings.Language);
        LoadPresets(_settings.PresetId);
        LoadPads();
        RefreshLocalizedDefaultLabels();
        _audioSession.UpdateSettings(_settings);
        RefreshDevicesAndHealth();
        RefreshRecordingsAndPartials();
        RefreshStageCaption();
    }

    private void ToggleKaraokePlayPause()
    {
        if (!_karaoke.IsLoaded)
        {
            LoadBuiltInPracticeTrack();
            if (!_karaoke.IsLoaded)
            {
                return;
            }
        }

        if (_karaoke.IsPlaying)
        {
            _karaoke.Pause();
            if (!IsLive) _auxPreview?.StopIfIdle();
        }
        else
        {
            if (_karaoke.CurrentPosition < TimeSpan.FromSeconds(1))
            {
                ResetSingingScore();
            }
            _karaoke.Play();
            if (!IsLive) _auxPreview?.EnsureStarted(_settings);
        }
        OnPropertyChanged(nameof(IsTrackPlaying));
    }

    private void StopKaraoke()
    {
        _karaoke.Stop();
        KaraokePositionSeconds = 0;
        ResetSingingScore();
        if (!IsLive) _auxPreview?.StopIfIdle();
        OnPropertyChanged(nameof(IsTrackPlaying));
    }

    private void AutoSelectDetectedVirtualCable()
    {
        var diag = VirtualCableAdvisor.Inspect(CaptureDevices, RenderDevices);
        if (diag.RecommendedRenderEndpoint is not null)
        {
            SelectedVirtualRenderEndpointId = diag.RecommendedRenderEndpoint.EndpointId;
        }
        else
        {
            StatusBannerMessage = T("Chưa thấy dây cáp ảo nào. Cài VB-CABLE rồi bấm F5.", "No virtual cable found. Install VB-CABLE, then press F5.");
        }
    }

    private async Task RunVirtualCableProbeAsync()
    {
        if (_cableProbe is null || IsProbingCable)
        {
            return;
        }

        IsProbingCable = true;
        CableProbeStatusText = T("Đang nghe thử đầu kia của dây trong vài giây. Bạn nói gì đó đi.", "Listening at the other end for a few seconds. Say something.");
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
        var (key, scale) = (_settings.Voice.Correction.Key, _settings.Voice.Correction.Scale);
        _settings.Voice = preset.Voice.Clone();
        _settings.Voice.Correction.TrackOnly = IsSingingTab;
        if (_karaoke.IsLoaded)
        {
            // Đang mở bài hát thì tông là của bài, đổi mặt không được đổi tông.
            _settings.Voice.Correction.Key = key;
            _settings.Voice.Correction.Scale = scale;
        }
        IsPresetModified = false;
        _suppressAutoApply = false;

        RefreshAllVoiceBindings();
        _audioSession.UpdateSettings(_settings);
        ReprocessQuickCheckIfReady();
        SaveSettingsQuietly();
        OnPropertyChanged(nameof(CanEditSelectedUserPreset));
        SyncSelectedVoice();
        RefreshStageCaption();
    }

    /// <summary>So hai giọng, bỏ qua tông và điệu vì đó là chuyện của bài hát.</summary>
    private static bool SameVoice(VoiceSettings a, VoiceSettings b)
    {
        return Key(a) == Key(b);

        static string Key(VoiceSettings v)
        {
            var copy = v.Clone();
            copy.CharacterMode ??= "normal";
            copy.Correction.Key = string.Empty;
            copy.Correction.Scale = string.Empty;
            return System.Text.Json.JsonSerializer.Serialize(copy);
        }
    }

    private void ResetVoiceToCurrentPreset()
    {
        if (_selectedPreset is not null)
        {
            ApplyPresetVoice(_selectedPreset);
            ReplayTryIfReady();
        }
    }

    private void OnDspChanged([System.Runtime.CompilerServices.CallerMemberName] string? prop = null)
    {
        OnPropertyChanged(prop);
        if (_suppressAutoApply) return;

        IsPresetModified = !SameVoice(_settings.Voice, Base);
        _audioSession.UpdateSettings(_settings);
        ReprocessQuickCheckIfReady();
        SaveSettingsQuietly();
        RefreshStageCaption();
    }

    private void ApplyRoutingChange([System.Runtime.CompilerServices.CallerMemberName] string? prop = null)
    {
        OnPropertyChanged(prop);
        _audioSession.UpdateSettings(_settings);
        _auxPreview?.UpdateRouting(_settings);
        SaveSettingsQuietly();
    }

    private Task RebindRouteAndRefreshHealthAsync() => RunEngineOpSerializedAsync(async () =>
    {
        SaveSettingsQuietly();
        await _audioSession.RebindRoutesIfLiveAsync(_settings, CancellationToken.None);
        SyncEngineStatus();
        RefreshDevicesAndHealth();
    });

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
        SpeakChoices();
        HotkeyStatusText = string.Empty;
        MuteHotkeyStatusText = string.Empty;
        UpdateRecordingDiskSpaceLabel();
        if (_isBuiltInPracticeLoaded)
        {
            var bundle = VocalPracticeTrackSynthesizer.CreateCMajorPracticeBundle();
            _lrcDoc = Strings.IsEnglish ? bundle.LyricsEn : bundle.LyricsVi;
            KaraokeTrackLabel = T("Nhạc tập hát, tông Đô trưởng", "Practice tune in C major");
        }
        else if (!_karaoke.IsLoaded)
        {
            KaraokeTrackLabel = T("Chưa mở bài nào", "Nothing open yet");
            LrcCurrentLine = T("Mở một bài rồi hát theo", "Open a song and sing along");
            LrcNextLine = Strings.SingDropHint;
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
        OnPropertyChanged(nameof(Base));
        OnPropertyChanged(nameof(EchoAmount));
    }

    private void SyncEngineStatus()
    {
        var state = _audioSession.State;
        var rec = _recorder.State == RecordState.Recording;
        var muted = _audioSession.MasterMute;

        StatusBadgeText = state switch
        {
            EngineState.Starting => T("Đang mở mic", "Opening the mic"),
            EngineState.Live when rec && muted => T("Đang ghi, đang im lặng", "Recording, muted"),
            EngineState.Live when rec => T("Đang ghi", "Recording"),
            EngineState.Live when muted => T("Mic bật, đang im lặng", "Mic on, muted"),
            EngineState.Live => T("Mic đang bật", "Mic is on"),
            EngineState.Stopping => T("Đang tắt mic", "Closing the mic"),
            EngineState.Error => T("Mic đã tắt vì có lỗi", "The mic stopped because of a problem"),
            _ => T("Mic đang tắt", "Mic is off")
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
        else if (HasErrorBanner && state is EngineState.Live or EngineState.Off)
        {
            HasErrorBanner = false;
            StatusBannerMessage = string.Empty;
        }

        OnPropertyChanged(nameof(EngineState));
        OnPropertyChanged(nameof(IsLive));
        OnPropertyChanged(nameof(IsRecording));
        OnPropertyChanged(nameof(LiveButtonText));
        OnPropertyChanged(nameof(RecordButtonText));
        OnPropertyChanged(nameof(WindowTitle));
        OnPropertyChanged(nameof(MasterMute));
        OnPropertyChanged(nameof(IsFaceAwake));
        RefreshStageCaption();
    }

    private static IReadOnlyList<HotkeyChoice> BuildHotkeys(string shiftKey, string altKey, string functionKey) =>
    [
        new("none", "Không dùng", "Not used", null),
        new("ctrl_shift", $"Ctrl + Shift + {shiftKey}", $"Ctrl + Shift + {shiftKey}", new HotkeyBinding { Modifiers = ["Ctrl", "Shift"], Key = shiftKey }),
        new("ctrl_alt", $"Ctrl + Alt + {altKey}", $"Ctrl + Alt + {altKey}", new HotkeyBinding { Modifiers = ["Ctrl", "Alt"], Key = altKey }),
        new("function", functionKey, functionKey, new HotkeyBinding { Modifiers = [], Key = functionKey })
    ];

    private static HotkeyChoice MatchHotkeyChoice(IReadOnlyList<HotkeyChoice> list, HotkeyBinding? binding)
    {
        if (binding is null || string.IsNullOrWhiteSpace(binding.Key))
        {
            return list[0];
        }
        // So cả tên phím bổ trợ, vì Ctrl+Shift+M và Ctrl+Alt+M đều có hai phím bổ trợ.
        return list.Skip(1).FirstOrDefault(c => c.Binding is not null &&
            string.Equals(c.Binding.Key, binding.Key, StringComparison.OrdinalIgnoreCase) &&
            c.Binding.Modifiers.ToHashSet(StringComparer.OrdinalIgnoreCase).SetEquals(binding.Modifiers ?? [])) ?? list[0];
    }

    private void DispatchToUi(Action action)
    {
        if (_disposed)
        {
            return;
        }
        var app = Application.Current;
        if (app?.Dispatcher is { } disp && !disp.CheckAccess())
        {
            disp.BeginInvoke(() =>
            {
                if (!_disposed)
                {
                    action();
                }
            });
        }
        else
        {
            action();
        }
    }

    /// <summary>Đổi decibel thành độ mở miệng: dưới -46 dB là ngậm, gần 0 dB là há hết cỡ.</summary>
    private static double ToMouth(float dbfs) =>
        !float.IsFinite(dbfs) || dbfs <= -46f ? 0.0 : Math.Clamp(Math.Pow((dbfs + 46.0) / 40.0, 1.5), 0.0, 1.0);

    private static string FormatTime(TimeSpan ts) => $"{(int)ts.TotalMinutes}:{ts.Seconds:D2}";

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_audioSession is WasapiAudioSession wasapiSession && _wasapiWarningHandler is not null)
        {
            wasapiSession.RuntimeWarning -= _wasapiWarningHandler;
        }
        if (_audioStateChangedHandler is not null)
        {
            _audioSession.StateChanged -= _audioStateChangedHandler;
        }
        if (_quickCheckStateChangedHandler is not null)
        {
            _quickCheck.StateChanged -= _quickCheckStateChangedHandler;
        }
        if (_previewPlayer is not null && _previewEndedHandler is not null)
        {
            _previewPlayer.PlaybackEnded -= _previewEndedHandler;
        }
        if (_karaokeEndedHandler is not null)
        {
            _karaoke.TrackEnded -= _karaokeEndedHandler;
        }
        SafeGuard.TryCancel(_countdownCts);
        SafeGuard.TryDispose(_countdownCts);
        SafeGuard.TryCancel(_convertCts);
        SafeGuard.TryDispose(_convertCts);
        SafeGuard.TryCancel(_peaksCts);
        SafeGuard.TryDispose(_peaksCts);
        SafeGuard.TryCancel(_soundImportCts);
        SafeGuard.TryDispose(_soundImportCts);
        SafeGuard.TryDispose(_soundImportGate);
        SafeGuard.TryDispose(_engineOpGate);
    }
}
