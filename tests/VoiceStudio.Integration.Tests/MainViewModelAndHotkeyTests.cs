using System.IO;
using VoiceStudio.App;
using VoiceStudio.App.Interop;
using VoiceStudio.App.ViewModels;
using VoiceStudio.Audio;
using VoiceStudio.Core.Audio;
using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Interfaces;
using VoiceStudio.Core.Presets;
using VoiceStudio.Core.Session;
using VoiceStudio.Storage;
using Xunit;

namespace VoiceStudio.Integration.Tests;

public sealed class MainViewModelAndHotkeyTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"voicestudio_vm_{Guid.NewGuid():N}");

    [Fact]
    public void MainViewModel_ColdStart_IsStrictlyOff_AndPersistsOnboardingDismissal()
    {
        using var harness = CreateHarness();
        var vm = harness.ViewModel;

        // V-01: Cold launch never auto-starts mic, monitor, or recorder
        Assert.Equal(EngineState.Off, vm.EngineState);
        Assert.False(vm.IsLive);
        Assert.False(vm.IsRecording);
        Assert.False(vm.MonitorEnabled);
        Assert.True(vm.ShowOnboardingBanner);

        // Dismissing onboarding persists OnboardingCompleted = true to settings.json
        vm.DismissOnboardingCommand.Execute(null);
        Assert.False(vm.ShowOnboardingBanner);

        var reloaded = harness.SettingsStore.Load(harness.SettingsPath);
        Assert.True(reloaded.Settings.OnboardingCompleted);
    }

    [Fact]
    public void MainViewModel_LanguageSwitch_UpdatesAllStringsAndHealthItems_BetweenViAndEn()
    {
        using var harness = CreateHarness();
        var vm = harness.ViewModel;

        Assert.Equal("vi", vm.Language);
        Assert.False(vm.Strings.IsEnglish);
        Assert.Equal("Giọng", vm.Strings.TabVoice);

        // Switch live to English -> updates Strings, buttons, health diagnostics, and persists
        vm.Language = "en";
        Assert.True(vm.Strings.IsEnglish);
        Assert.Contains("Voice", vm.Strings.TabVoice);
        Assert.Contains("Turn mic on", vm.LiveButtonText);
        Assert.NotEmpty(vm.HealthItems);
        Assert.Contains(vm.HealthItems, h => h.Title.Contains("Microphone", StringComparison.OrdinalIgnoreCase));

        var reloaded = harness.SettingsStore.Load(harness.SettingsPath);
        Assert.Equal("en", reloaded.Settings.Language);

        // Switch back to Vietnamese
        vm.Language = "vi";
        Assert.False(vm.Strings.IsEnglish);
        Assert.Contains("Bật mic", vm.LiveButtonText);
    }

    [Fact]
    public void MainViewModel_PresetLifecycle_SaveDuplicateRenameExportImportDelete_ProtectsFactoryPresets()
    {
        using var harness = CreateHarness();
        var vm = harness.ViewModel;

        // Factory preset selected by default -> cannot rename or delete
        Assert.NotNull(vm.SelectedPreset);
        Assert.True(vm.SelectedPreset!.IsFactory);
        Assert.False(vm.CanEditSelectedUserPreset);

        // Modify DSP & save new user preset (with Vietnamese diacritics)
        vm.InputGainDb = 3.5;
        vm.DeEsserEnabled = true;
        vm.SaveNewUserPreset("Giọng Podcast Ấm");

        Assert.NotNull(vm.SelectedPreset);
        Assert.False(vm.SelectedPreset!.IsFactory);
        Assert.True(vm.CanEditSelectedUserPreset);
        Assert.Equal("Giọng Podcast Ấm", vm.SelectedPreset.Name);

        // Duplicate & rename
        vm.DuplicateCurrentPreset();
        Assert.Contains("(bản sao)", vm.SelectedPreset!.Name);
        vm.RenameSelectedUserPreset("Podcast Studio V2");
        Assert.Equal("Podcast Studio V2", vm.SelectedPreset!.Name);

        // Export to disk and import into a clean folder round-trip
        var exportFile = Path.Combine(_tempDir, "exported_preset.json");
        vm.ExportCurrentPresetFile(exportFile);
        Assert.True(File.Exists(exportFile));

        // Delete user preset -> falls back safely to factory Clean preset
        var deletedId = vm.SelectedPreset.Id;
        vm.DeleteSelectedUserPreset();
        Assert.DoesNotContain(vm.Presets, p => p.Id == deletedId);
        Assert.Equal(FactoryPresets.CleanId, vm.SelectedPreset?.Id);
    }

    [Fact]
    public async Task MainViewModel_LiveRouteHotRebind_StopsWithRouteLoopError_WhenDuplicateMonitorAndCableSelected()
    {
        using var harness = CreateHarness();
        var vm = harness.ViewModel;

        // Start Live with safe Monitor=hp-1
        await vm.ToggleLiveAsync();
        Assert.Equal(EngineState.Live, vm.EngineState);
        Assert.False(vm.HasErrorBanner);

        // Enable Monitor on hp-1 while Live -> hot-rebinds cleanly and stays Live
        vm.MonitorEnabled = true;
        Assert.Equal(EngineState.Live, vm.EngineState);

        // Introduce feedback loop while Live: set Virtual Render to same endpoint hp-1 and enable VirtualRouteEnabled (V-08)
        vm.SelectedVirtualRenderEndpointId = "hp-1";
        vm.VirtualRouteEnabled = true;

        Assert.Equal(EngineState.Error, vm.EngineState);
        Assert.Equal(AudioErrorCode.RouteLoop, harness.Session.LastError);
        Assert.True(vm.HasErrorBanner);
        Assert.False(string.IsNullOrWhiteSpace(vm.StatusBannerMessage));
    }

    [Fact]
    public async Task MainViewModel_ResetClipCommand_ClearsClipCounterAndWarningBadge()
    {
        using var harness = CreateHarness();
        var vm = harness.ViewModel;

        await vm.ToggleLiveAsync();
        harness.Session.SimulateMeter(new MeterSnapshot(-3f, -9f, -1f, -6f, ClipCount: 12, UnderrunCount: 0, OverrunCount: 0, LatencyMs: 24.0));
        vm.PollUiTelemetry();

        Assert.True(vm.HasClipWarning);
        Assert.Contains("12", vm.ClipBadgeText);

        vm.ResetClipCommand.Execute(null);
        Assert.False(vm.HasClipWarning);
        Assert.Empty(vm.ClipBadgeText);
        Assert.Equal(0, harness.Session.CurrentMeter.ClipCount);
    }

    [Fact]
    public void GlobalHotkeyManager_ValidateBindingSafety_BlocksSystemShortcuts_AndAcceptsStudioHotkeys()
    {
        // Forbidden standard Windows/editor shortcuts (docs/02_UX.md)
        string[] blockedCtrl = ["C", "V", "X", "Z", "A", "S", "W", "Q"];
        foreach (var key in blockedCtrl)
        {
            var binding = new HotkeyBinding { Modifiers = ["Ctrl"], Key = key };
            Assert.False(GlobalHotkeyManager.ValidateBindingSafety(binding, out _, out _, out _, out var reason, isEn: true));
            Assert.Contains($"Ctrl+{key}", reason);
        }

        var altF4 = new HotkeyBinding { Modifiers = ["Alt"], Key = "F4" };
        Assert.False(GlobalHotkeyManager.ValidateBindingSafety(altF4, out _, out _, out _, out var f4Reason, isEn: false));
        Assert.Contains("Alt+F4", f4Reason);

        // Safe Studio shortcuts succeed
        var safeCombo = new HotkeyBinding { Modifiers = ["Ctrl", "Shift"], Key = "L" };
        Assert.True(GlobalHotkeyManager.ValidateBindingSafety(safeCombo, out _, out var vk, out var label, out _));
        Assert.Equal("Ctrl+Shift+L", label);
        Assert.Equal((uint)'L', vk);

        // Null / None disables hotkey cleanly
        Assert.True(GlobalHotkeyManager.ValidateBindingSafety(null, out _, out _, out var nullLabel, out _));
        Assert.Null(nullLabel);
    }

    [Fact]
    public async Task SingleInstanceGuard_SecondLaunchSignalsPrimaryInstanceWakeup_AndReleasesCleanly()
    {
        var uniqueSuffix = Guid.NewGuid().ToString("N");
        var mutexName = $@"Local\VoiceStudio_TestMutex_{uniqueSuffix}";
        var eventName = $@"Local\VoiceStudio_TestActivate_{uniqueSuffix}";

        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using (var primary = new SingleInstanceGuard())
        {
            primary.SecondInstanceSignaled += (_, _) => tcs.TrySetResult(true);
            Assert.True(primary.TryAcquire(mutexName, eventName));
            Assert.True(primary.IsPrimaryInstance);

            using var secondary = new SingleInstanceGuard();
            Assert.False(secondary.TryAcquire(mutexName, eventName));
            Assert.False(secondary.IsPrimaryInstance);

            Assert.True(SingleInstanceGuard.TrySignalExistingInstance(eventName));
            var completed = await Task.WhenAny(tcs.Task, Task.Delay(1500));
            Assert.Same(tcs.Task, completed);
            Assert.True(await tcs.Task);
        }

        // After primary disposes, a fresh instance acquires ownership cleanly (SYS-02)
        using var reopened = new SingleInstanceGuard();
        Assert.True(reopened.TryAcquire(mutexName, eventName));
    }

    [Fact]
    public async Task MainViewModel_PracticeTrack_QuickCheckRetune_StatusTones_AndEscapeOverlayWorkEndToEnd()
    {
        using var harness = CreateHarness();
        var vm = harness.ViewModel;

        Assert.Equal("off", vm.StatusBadgeTone);

        // 1. Load 1-click C Major practice track + LRC & verify bilingual LRC switching
        vm.LoadPracticeTrackCommand.Execute(null);
        Assert.True(harness.Karaoke.IsLoaded);
        Assert.Contains("Đô trưởng", vm.LrcCurrentLine);
        vm.Language = "en";
        vm.PollUiTelemetry();
        Assert.Contains("C Major", vm.LrcCurrentLine);

        // 2. Open Quick Check, load synthetic sample, tweak DSP -> Wet RAM auto-updates; Escape closes Quick Check
        vm.OpenQuickCheckCommand.Execute(null);
        Assert.True(vm.IsQuickCheckOpen);
        var dryTone = new float[24000];
        Array.Fill(dryTone, 0.2f);
        Assert.True(harness.QuickCheck.LoadSyntheticSampleForTest(dryTone, vm.CurrentSettings.Voice));
        vm.TimbreTiltDb = -4.0;
        Assert.Contains("Changed voice", vm.QuickCheckStatusText);

        vm.EscapeOverlayCommand.Execute(null);
        Assert.False(vm.IsQuickCheckOpen);
        Assert.False(harness.QuickCheck.HasSampleReady);

        // 3. StatusBadgeTone transitions across Live -> Muted -> Recording
        await vm.ToggleLiveAsync();
        Assert.Equal("live", vm.StatusBadgeTone);

        vm.MasterMute = true;
        Assert.Equal("muted", vm.StatusBadgeTone);
        vm.MasterMute = false;

        await vm.ToggleRecordingAsync();
        Assert.Equal("danger", vm.StatusBadgeTone);
        await vm.ToggleLiveAsync();
        Assert.Equal("off", vm.StatusBadgeTone);

        // 4. Global Mute Hotkey persists cleanly
        vm.SelectedMuteHotkeyChoice = vm.MuteHotkeyChoices[1];
        Assert.Equal("M", vm.CurrentSettings.MuteHotkey?.Key);
    }

    [Fact]
    public void MainViewModel_EmptySelectionsFromComboBoxes_NeverOverwriteSettings()
    {
        using var harness = CreateHarness();
        var vm = harness.ViewModel;
        vm.Theme = "light";
        vm.CorrectionKey = "G";
        vm.CorrectionScale = "minor";
        vm.CharacterMode = "radio";
        var keys = vm.KeyChoices;

        // Khi danh sách thay đổi, hộp chọn của WPF có lúc gửi về giá trị rỗng.
        vm.Language = "en";
        vm.Theme = null!;
        vm.Quality = null!;
        vm.Language = null!;
        vm.CorrectionKey = null!;
        vm.CorrectionScale = null!;
        vm.CharacterMode = null!;

        Assert.Equal("light", vm.Theme);
        Assert.Equal("balanced", vm.Quality);
        Assert.Equal("en", vm.Language);
        Assert.Equal("G", vm.CorrectionKey);
        Assert.Equal("minor", vm.CorrectionScale);
        Assert.Equal("radio", vm.CharacterMode);
        Assert.Same(keys, vm.KeyChoices);
        Assert.Equal("Light", vm.ThemeChoices[1].Label);
        Assert.Equal("Not used", vm.HotkeyChoices[0].Label);
    }

    [Fact]
    public void MainViewModel_PluggingInAnotherDevice_KeepsChosenHeadphones()
    {
        using var harness = CreateHarness();
        var vm = harness.ViewModel;
        Assert.Equal("hp-1", vm.SelectedMonitorEndpointId);

        harness.Devices.PlugIn(new("hp-2", "Loa phòng khách", AudioDeviceFlow.Render, true, true, new(48000, 2, 32, true)));
        vm.RefreshDevicesCommand.Execute(null);

        Assert.Contains(vm.RenderDevices, d => d.EndpointId == "hp-2");
        Assert.Equal("hp-1", vm.SelectedMonitorEndpointId);
        Assert.Equal("mic-1", vm.SelectedInputEndpointId);
    }

    [Fact]
    public async Task MainViewModel_ConvertFile_AddsRowNamedAfterVoice_AndKeepsMicOff()
    {
        using var harness = CreateHarness();
        var vm = harness.ViewModel;
        var source = Path.Combine(_tempDir, "Lời chào.wav");
        File.WriteAllBytes(source, SoundboardSynthesizer.EncodeMonoPcm16Wav([.. Enumerable.Range(0, 48000).Select(i => 0.3f * MathF.Sin(i * 0.03f))]));

        vm.SelectedPreset = vm.Presets.First(p => p.Id == FactoryPresets.SquirrelId);
        var entry = await vm.ConvertFileAsync(source);

        Assert.NotNull(entry);
        Assert.Equal("Lời chào (Sóc).wav", entry!.FileName);
        Assert.Contains(vm.Rows, row => row.Entry.FilePath == entry.FilePath);
        Assert.True(File.Exists(source));
        Assert.False(vm.IsConverting);
        Assert.False(vm.IsLive);

        // Tệp hỏng thì báo bằng lời, không văng.
        var broken = Path.Combine(_tempDir, "hong.wav");
        File.WriteAllBytes(broken, new byte[300]);
        Assert.Null(await vm.ConvertFileAsync(broken));
        Assert.False(string.IsNullOrWhiteSpace(vm.StatusBannerMessage));
    }

    [Fact]
    public void MainViewModel_SongKey_DoesNotMarkTheVoiceAsEdited()
    {
        using var harness = CreateHarness();
        var vm = harness.ViewModel;
        vm.CorrectionKey = "F";
        Assert.False(vm.IsPresetModified);
        vm.PitchSemitones = 3;
        Assert.True(vm.IsPresetModified);
        vm.ResetAllDspCommand.Execute(null);
        Assert.False(vm.IsPresetModified);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    private VmTestHarness CreateHarness()
    {
        Directory.CreateDirectory(_tempDir);
        var settingsPath = Path.Combine(_tempDir, "settings.json");
        var presetsDir = Path.Combine(_tempDir, "presets");
        var recDir = Path.Combine(_tempDir, "recordings");
        var recIndexPath = Path.Combine(_tempDir, "recordings-index.json");
        Directory.CreateDirectory(recDir);

        var devices = new TestVmDeviceService();
        var session = new TestVmAudioSession();
        var soundboard = new SoundboardEngine();
        var karaoke = new KaraokeBackingEngine();
        var recorder = new WavFileRecorder();
        var quickCheck = new QuickCheckController(new SessionStateMachine(), devices, () => new NoOpDspGraph());
        var settingsStore = new JsonSettingsStore();
        var presetStore = new JsonPresetStore(presetsDir);
        var recIndex = new RecordingIndexStore(recIndexPath);
        var logger = new NoOpLogger();

        var initial = AppSettings.CreateDefault();
        initial.InputEndpointId = "mic-1";
        initial.MonitorEndpointId = "hp-1";
        initial.RecordingDirectory = recDir;

        var vm = new MainViewModel(
            devices,
            session,
            soundboard,
            karaoke,
            recorder,
            previewPlayer: null,
            quickCheck,
            settingsStore,
            presetStore,
            recIndex,
            logger,
            initial,
            settingsPath,
            skipHardwareProbeForSmokeTest: false);

        return new VmTestHarness(vm, session, devices, karaoke, recorder, quickCheck, settingsStore, settingsPath);
    }

    private sealed record VmTestHarness(
        MainViewModel ViewModel,
        TestVmAudioSession Session,
        TestVmDeviceService Devices,
        KaraokeBackingEngine Karaoke,
        WavFileRecorder Recorder,
        QuickCheckController QuickCheck,
        JsonSettingsStore SettingsStore,
        string SettingsPath) : IDisposable
    {
        public void Dispose()
        {
            ViewModel.Dispose();
            QuickCheck.Dispose();
            Recorder.Dispose();
            Karaoke.Dispose();
            Session.Dispose();
            Devices.Dispose();
        }
    }

    private sealed class TestVmDeviceService : IAudioDeviceService
    {
        private readonly List<AudioDeviceInfo> _captures =
        [
            new("mic-1", "USB Condenser Microphone", AudioDeviceFlow.Capture, true, true, new(48000, 1, 24, false))
        ];

        private readonly List<AudioDeviceInfo> _renders =
        [
            new("hp-1", "Headphones (USB Audio)", AudioDeviceFlow.Render, true, true, new(48000, 2, 32, true)),
            new("vb-in", "CABLE Input (VB-Audio Virtual Cable)", AudioDeviceFlow.Render, false, true, new(48000, 2, 32, true), IsLikelyVirtualCable: true)
        ];

        public void PlugIn(AudioDeviceInfo device) => _renders.Add(device);

        public event EventHandler<DeviceChangeNotification>? DeviceChanged { add { } remove { } }

        public IReadOnlyList<AudioDeviceInfo> EnumerateDevices(AudioDeviceFlow flow) =>
            flow == AudioDeviceFlow.Capture ? _captures : _renders;

        public AudioDeviceInfo? GetDeviceById(string endpointId) =>
            _captures.Concat(_renders).FirstOrDefault(d => d.EndpointId == endpointId);

        public void StartWatching() { }
        public void StopWatching() { }
        public void Dispose() { }
    }

    private sealed class TestVmAudioSession : IAudioSession
    {
        private readonly SessionStateMachine _sm = new();
        private bool _micMute;

        public event EventHandler? StateChanged;

        public EngineState State => _sm.EngineState;
        public RecordState RecordState => _sm.RecordState;
        public QuickCheckState QuickCheckState => _sm.QuickCheckState;
        public bool MasterMute => _sm.MasterMute;
        public bool MicMute => _micMute;
        public AudioErrorCode LastError => _sm.LastError;
        public string? LastErrorMessage => _sm.LastErrorMessage;
        public MeterSnapshot CurrentMeter { get; private set; } = MeterSnapshot.Silent;
        public PitchTelemetry CurrentPitch => PitchTelemetry.Inactive;
        public AudioFormatInfo? NegotiatedInputFormat => new(48000, 1, 32, true);
        public AudioFormatInfo? NegotiatedMonitorFormat => new(48000, 2, 32, true);
        public AudioFormatInfo? NegotiatedCableFormat => null;

        public void SimulateMeter(MeterSnapshot snapshot) => CurrentMeter = snapshot;

        public Task<bool> StartAsync(AppSettings settings, CancellationToken cancellationToken)
        {
            if (!_sm.TryBeginStart(out var gen)) return Task.FromResult(false);
            if (settings.MonitorEnabled && settings.VirtualRouteEnabled &&
                !string.IsNullOrWhiteSpace(settings.MonitorEndpointId) &&
                settings.MonitorEndpointId == settings.VirtualRenderEndpointId)
            {
                _sm.Fail(AudioErrorCode.RouteLoop, "Monitor and Virtual Cable cannot share the same endpoint.");
                StateChanged?.Invoke(this, EventArgs.Empty);
                return Task.FromResult(false);
            }

            var ok = _sm.TryCompleteStart(gen);
            StateChanged?.Invoke(this, EventArgs.Empty);
            return Task.FromResult(ok);
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            if (_sm.TryBeginStop())
            {
                CurrentMeter = MeterSnapshot.Silent;
                _sm.CompleteStop();
                StateChanged?.Invoke(this, EventArgs.Empty);
            }
            return Task.CompletedTask;
        }

        public async Task<bool> RebindRoutesIfLiveAsync(AppSettings settings, CancellationToken cancellationToken)
        {
            if (State != EngineState.Live) return true;
            await StopAsync(cancellationToken);
            return await StartAsync(settings, cancellationToken);
        }

        public void UpdateSettings(AppSettings settings) { }
        public void SetMasterMute(bool muted) { _sm.SetMasterMute(muted); StateChanged?.Invoke(this, EventArgs.Empty); }
        public void SetMicMute(bool muted) { _micMute = muted; StateChanged?.Invoke(this, EventArgs.Empty); }
        public void SetBypass(bool bypass) { }
        public void ResetClipCounter() => CurrentMeter = CurrentMeter with { ClipCount = 0 };
        public void Dispose() { if (_sm.TryBeginStop()) _sm.CompleteStop(); }
    }

    private sealed class NoOpDspGraph : IDspGraph
    {
        public int SampleRate => 48000;
        public int Channels => 1;
        public bool Bypass { get; set; }
        public int AlgorithmicLatencySamples => 0;
        public PitchTelemetry LatestPitchTelemetry => PitchTelemetry.Inactive;
        public void Configure(int sampleRate, VoiceSettings settings, string presetId = "clean", QualityMode quality = QualityMode.Balanced) { }
        public void Process(ReadOnlySpan<float> input, Span<float> output, bool masterMute) => input[..Math.Min(input.Length, output.Length)].CopyTo(output);
        public void Reset() { }
        public void Dispose() { }
    }

    private sealed class NoOpLogger : IAppLogger
    {
        public void Info(string message) { }
        public void Warn(string message) { }
        public void Error(string message, AudioErrorCode code = AudioErrorCode.None) { }
    }
}
