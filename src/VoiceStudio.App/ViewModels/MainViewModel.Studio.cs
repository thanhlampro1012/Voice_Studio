using System.Collections.ObjectModel;
using System.IO;
using VoiceStudio.App.Services;
using VoiceStudio.App.Views;
using VoiceStudio.Audio;
using VoiceStudio.Core.Audio;
using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Diagnostics;
using VoiceStudio.Dsp;
using VoiceStudio.Storage;

namespace VoiceStudio.App.ViewModels;

/// <summary>Phần nhìn của studio: gương mặt và lời dưới mặt, thử giọng, vệt nốt, tiếng động, bản thu và đổi giọng cho tệp.</summary>
public sealed partial class MainViewModel
{
    private static readonly (int Fill, int Ink)[] PadColors =
    [
        (0xFFC83D, 0x2B1B00), (0xFF7F50, 0x33100A), (0x3DB389, 0x04261A), (0xFF9EC4, 0x4A1030), (0x8AD1F2, 0x07283A),
        (0xC7E05A, 0x1F2A05), (0xD0293F, 0xFFFFFF), (0x2458E6, 0xFFFFFF), (0x7A3FA8, 0xFFFFFF), (0xF2D5C4, 0x3A1A12)
    ];

    private readonly SoundClipStore? _soundStore;
    private CancellationTokenSource? _countdownCts;
    private CancellationTokenSource? _convertCts;
    private CancellationTokenSource? _peaksCts;
    private CancellationTokenSource? _soundImportCts;
    private double _faceLevel;
    private string _stageCaption = string.Empty;
    private bool _isQuickCheckOpen;
    private bool _isCountingDown;
    private double _quickCheckProgressSec;
    private string _quickCheckStatusText = string.Empty;
    private VoiceCard? _selectedVoice;
    private RecordingRow? _playingRow;
    private bool _isConverting;
    private double _convertProgress;
    private string _convertLabel = string.Empty;
    private string _pitchNoteDisplay = string.Empty;
    private int _voicedCount;
    private int _goodCount;

    /// <summary>Điểm mới của vệt nốt: số nốt MIDI (NaN khi nghỉ hơi) và có đúng nốt không.</summary>
    public event Action<double, bool>? PitchSampled;
    public event Action? PitchCleared;

    public ObservableCollection<VoiceCard> Voices { get; } = [];
    public ObservableCollection<SoundPad> Pads { get; } = [];
    public ObservableCollection<RecordingRow> Rows { get; } = [];

    // Danh sách lựa chọn bằng lời
    public IReadOnlyList<Choice> KeyChoices { get; } = [.. new[] { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" }
        .Select((k, i) => new Choice(k, $"{PitchTrail.NoteName(i, false)} ({k})", k))];
    public IReadOnlyList<Choice> ScaleChoices { get; } = [new("chromatic", "Mọi nốt", "Every note"), new("major", "Trưởng", "Major"), new("minor", "Thứ", "Minor")];
    public IReadOnlyList<Choice> CharacterChoices { get; } = [new("normal", "Người", "Human"), new("robot", "Rô-bốt", "Robot"), new("radio", "Bộ đàm", "Radio")];
    public IReadOnlyList<Choice> ThemeChoices { get; } = [new("dark", "Tối", "Dark"), new("light", "Sáng", "Light")];
    public IReadOnlyList<Choice> LanguageChoices { get; } = [new("vi", "Tiếng Việt", "Tiếng Việt"), new("en", "English", "English")];
    public IReadOnlyList<Choice> QualityChoices { get; } = [new("balanced", "Nhanh", "Fast"), new("safe", "Chắc chắn", "Steady")];

    private void SpeakChoices()
    {
        foreach (var choice in KeyChoices.Concat(ScaleChoices).Concat(CharacterChoices).Concat(ThemeChoices).Concat(QualityChoices).Concat(HotkeyChoices).Concat(MuteHotkeyChoices))
        {
            choice.Speak(Strings.IsEnglish);
        }
    }

    // Sân khấu
    public VoiceSettings Base => _selectedPreset?.Voice ?? new VoiceSettings();
    public string CurrentName => VoiceLook.NameOf(_selectedPreset, Strings.IsEnglish);
    public string CurrentDescription => IsPresetModified
        ? T("Bạn đã chỉnh khác bản gốc. Ưng thì lưu lại nhé.", "You have changed this one. Save it if you like it.")
        : VoiceLook.DescriptionOf(_selectedPreset, Strings.IsEnglish);
    public VoiceLook CurrentLook => VoiceLook.For(_selectedPreset);
    public double EchoAmount => Math.Max(EchoWet, ReverbWet);
    public bool IsFaceAwake => IsLive || IsQuickCheckOpen || _playingRow is not null;
    public double FaceLevel { get => _faceLevel; private set => SetProperty(ref _faceLevel, value); }
    public string StageCaption { get => _stageCaption; private set => SetProperty(ref _stageCaption, value); }
    private bool IsSingingTab => _selectedTabIndex == 1;

    public VoiceCard? SelectedVoice
    {
        get => _selectedVoice;
        set
        {
            if (value is not null && !ReferenceEquals(value, _selectedVoice))
            {
                SelectedPreset = value.Preset;
            }
        }
    }

    private void RebuildVoices()
    {
        Voices.Clear();
        foreach (var p in Presets)
        {
            Voices.Add(new VoiceCard(p, VoiceLook.NameOf(p, Strings.IsEnglish), VoiceLook.For(p)));
        }
        SyncSelectedVoice();
    }

    private void SyncSelectedVoice()
    {
        _selectedVoice = Voices.FirstOrDefault(v => v.Preset.Id == _selectedPreset?.Id);
        OnPropertyChanged(nameof(SelectedVoice));
        OnPropertyChanged(nameof(CurrentName));
        OnPropertyChanged(nameof(CurrentDescription));
        OnPropertyChanged(nameof(CurrentLook));
        OnPropertyChanged(nameof(ConvertButtonText));
        OnPropertyChanged(nameof(Base));
    }

    /// <summary>Dòng chữ dưới gương mặt. Việc cần làm ngay được ưu tiên hơn lời mô tả.</summary>
    private void RefreshStageCaption()
    {
        OnPropertyChanged(nameof(EchoAmount));
        if (IsQuickCheckOpen)
        {
            StageCaption = QuickCheckStatusText;
        }
        else if (IsLive && MasterMute)
        {
            StageCaption = T("Đang im lặng, không ai nghe thấy bạn.", "Muted. Nobody can hear you.");
        }
        else if (HasSpeakerWarning)
        {
            StageCaption = T("Tiếng đang ra loa, dễ bị hú. Đeo tai nghe nhé.", "This is playing on speakers and may howl. Use headphones.");
        }
        else if (IsLive && !MonitorEnabled && !VirtualRouteEnabled && !IsRecording)
        {
            StageCaption = T("Mic bật rồi nhưng chưa ai nghe thấy. Bấm Nghe giọng mình, hoặc gửi vào cuộc gọi.", "The mic is on but nobody hears it. Press Hear myself, or send it to a call.");
        }
        else if (Bypass)
        {
            StageCaption = T("Đang nghe giọng gốc.", "Hearing your original voice.");
        }
        else if (Math.Abs(PitchSemitones) < 0.05 && Math.Abs(TimbreTiltDb) < 0.05)
        {
            StageCaption = T("Kéo gương mặt lên xuống để đổi giọng", "Drag the face up or down to change the voice");
        }
        else
        {
            var pitch = Fader.DescribePitch(PitchSemitones, Strings.IsEnglish);
            var tone = Fader.DescribeTone(TimbreTiltDb, Strings.IsEnglish);
            StageCaption = Math.Abs(TimbreTiltDb) < 0.05 ? pitch
                : Math.Abs(PitchSemitones) < 0.05 ? tone
                : $"{pitch}, {tone.ToLower(System.Globalization.CultureInfo.CurrentCulture)}";
        }
    }

    // Thử giọng: nói một câu, tự phát lại bằng giọng đã đổi, chọn mặt khác là nghe lại ngay
    public bool IsQuickCheckOpen
    {
        get => _isQuickCheckOpen;
        private set
        {
            if (SetProperty(ref _isQuickCheckOpen, value))
            {
                OnPropertyChanged(nameof(IsFaceAwake));
                RefreshStageCaption();
            }
        }
    }

    public bool IsQuickCheckCapturing => _quickCheck.State == QuickCheckState.Capturing || _isCountingDown;
    public bool IsQuickCheckReady => _quickCheck.HasSampleReady && !_isCountingDown && _quickCheck.State != QuickCheckState.Capturing;
    public bool IsQuickCheckIdle => IsQuickCheckOpen && !IsQuickCheckCapturing && !IsQuickCheckReady;
    public bool IsPlayingDry => _quickCheck.State == QuickCheckState.PlayingDry;
    public bool IsPlayingWet => _quickCheck.State == QuickCheckState.PlayingWet;
    public double QuickCheckProgressSec { get => _quickCheckProgressSec; private set => SetProperty(ref _quickCheckProgressSec, value); }

    public string QuickCheckStatusText
    {
        get => _quickCheckStatusText;
        private set
        {
            if (SetProperty(ref _quickCheckStatusText, value))
            {
                RefreshStageCaption();
            }
        }
    }

    private void OpenQuickCheckPanel()
    {
        if (IsLive || IsRecording)
        {
            StatusBannerMessage = T("Tắt mic trước rồi mới thử giọng được.", "Turn the mic off first, then try your voice.");
            return;
        }

        _previewPlayer?.Stop();
        SyncPlayingRow();
        _auxPreview?.Stop();
        QuickCheckProgressSec = 0;
        QuickCheckStatusText = T("Nói một câu bất kỳ, tối đa 10 giây.", "Say anything, up to 10 seconds.");
        IsQuickCheckOpen = true;
        SyncQuickCheckStatus();
    }

    private void TryVoice()
    {
        if (!IsQuickCheckOpen)
        {
            OpenQuickCheckPanel();
        }
        if (IsQuickCheckOpen)
        {
            _ = RunQuickCheckCountdownAndCaptureAsync();
        }
    }

    private void CloseQuickCheckPanel()
    {
        SafeGuard.TryCancel(_countdownCts);
        _isCountingDown = false;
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

        _quickCheck.StopPlaybackOnly();
        SafeGuard.TryDispose(_countdownCts);
        var cts = _countdownCts = new CancellationTokenSource();
        var token = cts.Token;

        try
        {
            _isCountingDown = true;
            QuickCheckProgressSec = 0;
            SyncQuickCheckStatus();
            for (var s = 3; s >= 1; s--)
            {
                QuickCheckStatusText = T($"Nói sau {s}", $"Speak in {s}");
                await Task.Delay(800, token);
            }

            if (ReferenceEquals(_countdownCts, cts))
            {
                _isCountingDown = false;
            }
            QuickCheckStatusText = T("Nói đi, mình đang nghe", "Go ahead, listening");
            var progress = new Progress<double>(sec =>
            {
                QuickCheckProgressSec = Math.Clamp(sec, 0, 10);
                if (_quickCheck.State == QuickCheckState.Capturing)
                {
                    var left = Math.Max(0, (int)Math.Ceiling(10 - sec));
                    QuickCheckStatusText = T($"Đang nghe, còn {left} giây", $"Listening, {left} seconds left");
                }
            });

            var ok = await _quickCheck.CaptureTenSecondsAsync(_settings, progress, token);
            SyncQuickCheckStatus();
            if (ok)
            {
                CompleteAndDismissOnboarding();
                PlayQuickCheck(wet: true);
            }
            else
            {
                QuickCheckStatusText = string.IsNullOrWhiteSpace(_quickCheck.LastErrorMessage)
                    ? T("Chưa nghe thấy gì. Thử nói lại nhé.", "Did not catch anything. Try again.")
                    : _quickCheck.LastErrorMessage!;
            }
        }
        catch (OperationCanceledException)
        {
            // Người dùng bấm Thôi trong lúc đếm.
        }
        finally
        {
            if (ReferenceEquals(_countdownCts, cts))
            {
                _isCountingDown = false;
                SyncQuickCheckStatus();
            }
        }
    }

    private void FinishQuickCheckEarly()
    {
        if (_isCountingDown)
        {
            CloseQuickCheckPanel();
            return;
        }
        _quickCheck.FinishCaptureEarly();
    }

    private void PlayQuickCheck(bool wet)
    {
        if ((wet && IsPlayingWet) || (!wet && IsPlayingDry))
        {
            _quickCheck.StopPlaybackOnly();
            return;
        }

        QuickCheckStatusText = !_quickCheck.TryPlaySample(wet, _settings.MonitorEndpointId, _settings.Routing.MonitorVolume, MasterMute, out var err)
            ? err
            : wet ? T($"Bạn trong giọng {CurrentName}", $"You as {CurrentName}") : T("Giọng thật của bạn", "Your real voice");
        SyncQuickCheckStatus();
    }

    private void ReprocessQuickCheckIfReady()
    {
        if (_quickCheck.HasSampleReady && _quickCheck.ReprocessWetBuffer(_settings))
        {
            QuickCheckStatusText = T("Đã đổi theo. Bấm Giọng đổi để nghe.", "Updated. Press Changed voice to hear it.");
            SyncQuickCheckStatus();
        }
    }

    private void ReplayTryIfReady()
    {
        if (IsQuickCheckOpen && IsQuickCheckReady)
        {
            _quickCheck.StopPlaybackOnly();
            PlayQuickCheck(wet: true);
        }
    }

    private void SyncQuickCheckStatus()
    {
        OnPropertyChanged(nameof(IsQuickCheckCapturing));
        OnPropertyChanged(nameof(IsQuickCheckReady));
        OnPropertyChanged(nameof(IsQuickCheckIdle));
        OnPropertyChanged(nameof(IsPlayingDry));
        OnPropertyChanged(nameof(IsPlayingWet));
    }

    // Vệt nốt khi hát
    public string PitchNoteDisplay { get => _pitchNoteDisplay; private set => SetProperty(ref _pitchNoteDisplay, value); }
    public string SingingScoreText => _voicedCount < 40
        ? (IsLive ? T("Hát đi, nốt sẽ hiện ở đây.", "Sing and the notes show up here.") : T("Bật mic rồi hát, nốt sẽ hiện ở đây.", "Turn the mic on and sing. The notes show up here."))
        : T($"Đúng nốt {Math.Round(100.0 * _goodCount / _voicedCount)}%", $"On the note {Math.Round(100.0 * _goodCount / _voicedCount)}%");

    private void OnTabChanged()
    {
        if (_settings.Voice.Correction.TrackOnly != IsSingingTab)
        {
            _settings.Voice.Correction.TrackOnly = IsSingingTab;
            _audioSession.UpdateSettings(_settings);
        }
        if (_selectedTabIndex == 3)
        {
            LoadPeaks();
        }
    }

    private void PollPitch()
    {
        if (!IsSingingTab)
        {
            return;
        }

        var pt = _audioSession.CurrentPitch;
        if (!pt.IsVoiced || pt.DetectedFrequencyHz <= 0)
        {
            PitchNoteDisplay = string.Empty;
            PitchSampled?.Invoke(double.NaN, false);
            return;
        }

        AddPitch(69 + (12 * Math.Log2(pt.DetectedFrequencyHz / 440.0)));
    }

    internal void AddPitch(double midi)
    {
        // Lệch dưới 35 phần trăm nửa cung so với nốt gần nhất trong điệu thì tính là đúng.
        var near = (int)Math.Round(midi);
        var good = PitchTrail.IsInScale(near, CorrectionKey, CorrectionScale) && Math.Abs(midi - near) <= 0.35;
        _voicedCount++;
        if (good)
        {
            _goodCount++;
        }
        PitchNoteDisplay = PitchTrail.NoteName(near, Strings.IsEnglish);
        PitchSampled?.Invoke(midi, good);
        OnPropertyChanged(nameof(SingingScoreText));
    }

    private void ResetSingingScore()
    {
        _voicedCount = 0;
        _goodCount = 0;
        PitchNoteDisplay = string.Empty;
        PitchCleared?.Invoke();
        OnPropertyChanged(nameof(SingingScoreText));
    }

    // Tiếng động
    public bool CanAddSounds => _soundStore is not null;

    private void LoadPads()
    {
        Pads.Clear();
        var order = SoundboardSynthesizer.CreateDefaultClips().Select(c => c.Id).ToList();
        foreach (var user in _soundStore?.LoadAll() ?? [])
        {
            _soundboard.AddClip(user);
            order.Add(user.Id);
        }

        var clips = _soundboard.Clips.ToDictionary(c => c.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var id in order.Where(clips.ContainsKey))
        {
            var clip = clips[id];
            var i = Pads.Count;
            var (fill, ink) = PadColors[i % PadColors.Length];
            Pads.Add(new SoundPad(id, Strings.IsEnglish ? clip.DisplayNameEn : clip.DisplayNameVi, i < 9 ? $"{i + 1}" : i == 9 ? "0" : string.Empty,
                VoiceLook.Rgb(fill), VoiceLook.Rgb(ink), Guid.TryParse(id, out _)));
        }
    }

    public void TriggerPad(SoundPad pad)
    {
        _soundboard.Trigger(pad.Id);
        if (!IsLive)
        {
            _auxPreview?.EnsureStarted(_settings);
        }
    }

    private readonly SemaphoreSlim _soundImportGate = new(1, 1);

    public async Task AddSoundFilesAsync(IEnumerable<string> files)
    {
        if (_disposed || _soundStore is null)
        {
            return;
        }

        SafeGuard.TryCancel(_soundImportCts);
        var gateEntered = false;
        var addedAny = false;
        SoundboardClipInfo? lastAdded = null;
        try
        {
            await _soundImportGate.WaitAsync();
            gateEntered = true;
            if (_disposed)
            {
                return;
            }

            SafeGuard.TryDispose(_soundImportCts);
            _soundImportCts = new CancellationTokenSource();
            var ct = _soundImportCts.Token;

            foreach (var file in files)
            {
                if (_disposed || ct.IsCancellationRequested)
                {
                    break;
                }

                try
                {
                    var samples = await Task.Run(() => AudioFileVoice.DecodeMono48k(file, SoundClipStore.MaxSeconds), ct);
                    if (_disposed || ct.IsCancellationRequested)
                    {
                        break;
                    }

                    var clip = await Task.Run(() => _soundStore.Add(Path.GetFileNameWithoutExtension(file), samples), ct);
                    _soundboard.AddClip(clip);
                    lastAdded = clip;
                    addedAny = true;
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    if (_disposed || ct.IsCancellationRequested)
                    {
                        break;
                    }

                    StatusBannerMessage = T($"Chưa thêm được {Path.GetFileName(file)}: {ex.Message}", $"Could not add {Path.GetFileName(file)}: {ex.Message}");
                }
            }

            if (addedAny && !_disposed)
            {
                IReadOnlyList<SoundboardClipInfo> allUser;
                int verBefore;
                do
                {
                    verBefore = Volatile.Read(ref _padsMutationVersion);
                    allUser = await Task.Run(() => _soundStore.LoadAll());
                }
                while (!_disposed && Volatile.Read(ref _padsMutationVersion) != verBefore);

                if (!_disposed)
                {
                    RebuildPadsFromClips(allUser);
                    if (lastAdded is not null)
                    {
                        StatusBannerMessage = T($"Đã thêm {lastAdded.DisplayNameVi}.", $"Added {lastAdded.DisplayNameEn}.");
                    }
                }
            }
        }
        catch (ObjectDisposedException)
        {
            // ViewModel đã đóng khi đang nhập âm thanh.
        }
        finally
        {
            if (gateEntered)
            {
                try { _soundImportGate.Release(); } catch (ObjectDisposedException) { }
            }
        }
    }

    private void RebuildPadsFromClips(IReadOnlyList<SoundboardClipInfo> userClips)
    {
        Pads.Clear();
        var order = SoundboardSynthesizer.CreateDefaultClips().Select(c => c.Id).ToList();
        foreach (var user in userClips)
        {
            _soundboard.AddClip(user);
            order.Add(user.Id);
        }

        var clips = _soundboard.Clips.ToDictionary(c => c.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var id in order.Where(clips.ContainsKey))
        {
            var clip = clips[id];
            var i = Pads.Count;
            var (fill, ink) = PadColors[i % PadColors.Length];
            Pads.Add(new SoundPad(id, Strings.IsEnglish ? clip.DisplayNameEn : clip.DisplayNameVi, i < 9 ? $"{i + 1}" : i == 9 ? "0" : string.Empty,
                VoiceLook.Rgb(fill), VoiceLook.Rgb(ink), Guid.TryParse(id, out _)));
        }
    }

    private void RemovePad(SoundPad pad)
    {
        if (pad.IsUser && _soundStore is not null && _soundStore.Remove(pad.Id))
        {
            Interlocked.Increment(ref _padsMutationVersion);
            _soundboard.RemoveClip(pad.Id);
            LoadPads();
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

    // Bản thu
    public bool HasNoRecordings => Rows.Count == 0;

    private void RebuildRows()
    {
        var known = Rows.Where(r => r.Peaks is not null).GroupBy(r => r.Entry.FilePath).ToDictionary(g => g.Key, g => g.First().Peaks);
        var playing = _playingRow?.Entry.Id;
        Rows.Clear();
        foreach (var rec in _recordingIndex.LoadEntries())
        {
            Rows.Add(new RecordingRow(rec, Strings.IsEnglish) { Peaks = known.GetValueOrDefault(rec.FilePath) });
        }
        _playingRow = Rows.FirstOrDefault(r => r.Entry.Id == playing);
        OnPropertyChanged(nameof(HasNoRecordings));
        if (_selectedTabIndex == 3)
        {
            LoadPeaks();
        }
    }

    /// <summary>Đọc sóng âm ở luồng nền, chỉ khi người dùng mở trang bản thu.</summary>
    private void LoadPeaks()
    {
        SafeGuard.TryCancel(_peaksCts);
        SafeGuard.TryDispose(_peaksCts);
        var cts = _peaksCts = new CancellationTokenSource();
        var todo = Rows.Where(r => r.Peaks is null).Take(60).ToList();
        if (todo.Count == 0)
        {
            return;
        }
        _ = Task.Run(() =>
        {
            foreach (var row in todo)
            {
                if (cts.IsCancellationRequested)
                {
                    return;
                }
                try
                {
                    var peaks = AudioFileVoice.ReadPeaks(row.Entry.FilePath, 160);
                    DispatchToUi(() => row.Peaks = peaks);
                }
                catch (Exception ex)
                {
                    _logger.Warn($"Could not draw waveform: {ex.GetType().Name}");
                }
            }
        }, cts.Token);
    }

    public void PlayOrStopRecording(RecordingRow row)
    {
        if (_previewPlayer is null) return;

        var same = _previewPlayer.IsPlaying && string.Equals(_previewPlayer.ActiveFilePath, row.Entry.FilePath, StringComparison.OrdinalIgnoreCase);
        _previewPlayer.Stop();
        if (!same)
        {
            if (IsQuickCheckOpen)
            {
                CloseQuickCheckPanel();
            }
            if (!_previewPlayer.TryPlay(row.Entry.FilePath, _settings.MonitorEndpointId, MasterMute, _settings.Routing.MonitorVolume))
            {
                StatusBannerMessage = T("Không phát được. Xem lại tai nghe ở cuối cửa sổ.", "Could not play it. Check your headphones at the bottom.");
            }
        }
        SyncPlayingRow();
    }

    private void SyncPlayingRow()
    {
        var path = _previewPlayer is { IsPlaying: true } ? _previewPlayer.ActiveFilePath : null;
        var now = path is null ? null : Rows.FirstOrDefault(r => string.Equals(r.Entry.FilePath, path, StringComparison.OrdinalIgnoreCase));
        if (!ReferenceEquals(now, _playingRow))
        {
            if (_playingRow is not null)
            {
                _playingRow.IsPlaying = false;
                _playingRow.Progress = 0;
            }
            _playingRow = now;
            OnPropertyChanged(nameof(IsFaceAwake));
        }
        if (now is not null)
        {
            now.IsPlaying = true;
            var rawProgress = _previewPlayer!.Progress;
            now.Progress = double.IsFinite(rawProgress) ? Math.Clamp(rawProgress, 0.0, 1.0) : 0.0;
        }
    }

    private double PlayingRowLevel()
    {
        if (_playingRow is not { Peaks: { Length: > 0 } peaks } row) return 0;
        var p = double.IsFinite(row.Progress) ? Math.Clamp(row.Progress, 0.0, 0.999999) : 0.0;
        var idx = Math.Clamp((int)(p * peaks.Length), 0, peaks.Length - 1);
        return Math.Min(1, peaks[idx] * 1.4);
    }

    public void RenameRecording(RecordingRow row, string name)
    {
        try
        {
            if (_playingRow == row)
            {
                _previewPlayer?.Stop();
            }
            _recordingIndex.RenameEntry(row.Entry.Id, name);
            RefreshRecordingsAndPartials();
        }
        catch (Exception ex)
        {
            StatusBannerMessage = T($"Chưa đổi tên được: {ex.Message}", $"Could not rename: {ex.Message}");
        }
    }

    public void DeleteRecording(RecordingRow row)
    {
        if (_playingRow == row)
        {
            _previewPlayer?.Stop();
        }
        if (_recordingIndex.RemoveEntry(row.Entry.Id, deleteFileFromDisk: true))
        {
            RefreshRecordingsAndPartials();
            StatusBannerMessage = T($"Đã xóa {row.Title}.", $"Deleted {row.Title}.");
        }
    }

    // Đổi giọng cho tệp có sẵn
    public bool IsConverting { get => _isConverting; private set => SetProperty(ref _isConverting, value); }
    public double ConvertProgress { get => _convertProgress; private set => SetProperty(ref _convertProgress, value); }
    public string ConvertLabel { get => _convertLabel; private set => SetProperty(ref _convertLabel, value); }
    public string ConvertButtonText => T($"Đổi sang {CurrentName}", $"Turn into {CurrentName}");

    /// <summary>Tạo một tệp WAV mới bằng giọng đang chọn. Tệp gốc giữ nguyên.</summary>
    public async Task<RecordingEntry?> ConvertFileAsync(string sourcePath, string? title = null)
    {
        if (IsConverting)
        {
            return null;
        }

        var voiceName = CurrentName;
        var stem = title ?? Path.GetFileNameWithoutExtension(sourcePath);
        var safeStem = string.Join(' ', $"{stem} ({voiceName})".Split(Path.GetInvalidFileNameChars()));
        var voice = _settings.Voice.Clone();
        voice.Correction.TrackOnly = false;
        var presetId = _settings.PresetId;
        SafeGuard.TryDispose(_convertCts);
        _convertCts = new CancellationTokenSource();
        var token = _convertCts.Token;

        IsConverting = true;
        ConvertProgress = 0;
        ConvertLabel = T($"Đang đổi {stem} sang giọng {voiceName}", $"Turning {stem} into {voiceName}");
        try
        {
            Directory.CreateDirectory(EffectiveRecordingDirectory);
            var target = RecordingIndexStore.GetFreePath(EffectiveRecordingDirectory, safeStem);
            var progress = new Progress<double>(v => ConvertProgress = v);
            await Task.Run(() => AudioFileVoice.Convert(sourcePath, target, voice, presetId, () => new VoiceDspGraph(), progress, token), token);
            var entry = IndexWav(target);
            StatusBannerMessage = T($"Xong. Bản mới tên là {RecordingRow.TitleOf(entry, false)}.", $"Done. The new one is called {RecordingRow.TitleOf(entry, true)}.");
            return entry;
        }
        catch (OperationCanceledException)
        {
            StatusBannerMessage = T("Đã dừng đổi giọng.", "Stopped.");
            return null;
        }
        catch (Exception ex)
        {
            StatusBannerMessage = T($"Chưa đổi được tệp này: {ex.Message}", $"Could not change this file: {ex.Message}");
            return null;
        }
        finally
        {
            IsConverting = false;
        }
    }
}
