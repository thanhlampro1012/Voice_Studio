using VoiceStudio.App.ViewModels;

namespace VoiceStudio.App.Services;

/// <summary>
/// Full 100% bilingual Vietnamese (mandatory default) & English UI localization resource model (F-V09).
/// Raising PropertyChanged(string.Empty) updates every bound control across all 5 tabs instantly without restarting.
/// </summary>
public sealed class AppStrings : ObservableObject
{
    private bool _isEn;

    public bool IsEnglish => _isEn;
    public string CurrentLanguage => _isEn ? "en" : "vi";

    public void SetLanguage(string? code)
    {
        var nextEn = string.Equals(code?.Trim(), "en", StringComparison.OrdinalIgnoreCase);
        if (_isEn == nextEn)
        {
            return;
        }

        _isEn = nextEn;
        OnPropertyChanged(string.Empty);
    }

    // Tabs & Header
    public string TabVoice => _isEn ? "1. Voice" : "1. Giọng nói";
    public string TabSinging => _isEn ? "2. Karaoke / Singing" : "2. Karaoke / Hát";
    public string TabSoundboard => _isEn ? "3. Soundboard" : "3. Soundboard";
    public string TabRecordings => _isEn ? "4. Recordings & Routes" : "4. Bản thu & Kết nối";
    public string TabSettings => _isEn ? "5. Settings" : "5. Cài đặt";

    public string BtnStartLive => _isEn ? "Start Live" : "Bắt đầu Live";
    public string BtnStopLive => _isEn ? "Stop Live" : "Dừng Live";
    public string BtnQuickCheck => _isEn ? "Quick Check A/B (10s)" : "Nghe thử A/B (10s)";
    public string BtnRecord => _isEn ? "Record WAV" : "Ghi âm WAV";
    public string BtnStopRecord => _isEn ? "Stop Rec" : "Dừng ghi";
    public string BtnMasterMute => _isEn ? "Master Mute" : "Tắt tiếng tổng";
    public string BtnExit => _isEn ? "Exit" : "Thoát";
    public string BtnRefreshDevices => _isEn ? "Refresh" : "Làm mới";

    // Device Strip & Warnings
    public string LblInputMic => _isEn ? "Input Mic:" : "Mic đầu vào:";
    public string LblMonitorOut => _isEn ? "Headphones:" : "Tai nghe nghe thử:";
    public string LblMonitorToggle => _isEn ? "Monitor" : "Nghe thử";
    public string LblMicMute => _isEn ? "Mute Mic" : "Tắt Mic";
    public string LblBypass => _isEn ? "A/B Bypass (Dry)" : "Bỏ qua hiệu ứng (Gốc)";
    public string WarnSpeakerFeedback => _isEn ? "Speaker selected: feedback risk! " : "Cảnh báo: Loa ngoài dễ hú âm! ";
    public string WarnBluetoothLatency => _isEn ? "Bluetooth high latency " : "Bluetooth độ trễ cao ";

    // Interactive 4-Step Onboarding
    public string OnboardingTitle => _isEn
        ? "Quick 60-Second Guided Setup (Microphone stays OFF until you click Test Mic, Quick Check, or Start Live):"
        : "Thiết lập nhanh 60 giây (Mic luôn TẮT cho tới khi bạn bấm Kiểm tra Mic, Nghe thử A/B hoặc Bắt đầu Live):";

    public string OnboardingSteps => _isEn
        ? "Step 1: Pick Input Mic  ->  Step 2: Test Mic Level or Quick Check A/B  ->  Step 3: Pick Wired Headphones  ->  Step 4: Choose Preset"
        : "Bước 1: Chọn Mic đầu vào  ->  Bước 2: Kiểm tra mức Mic hoặc Nghe thử A/B  ->  Bước 3: Chọn Tai nghe có dây  ->  Bước 4: Chọn Preset";

    public string BtnTestMicStart => _isEn ? "Test Mic Level" : "Kiểm tra mức Mic";
    public string BtnTestMicStop => _isEn ? "Stop Mic Test" : "Dừng kiểm tra Mic";
    public string BtnDismissOnboarding => _isEn ? "Finish / Skip" : "Hoàn tất / Bỏ qua";

    // Quick Check A/B Drawer
    public string QuickCheckHeader => _isEn
        ? "Quick Check A/B in RAM (Max 10s · Zero Disk Write · Blocked from Virtual Cable · Auto-Releases Mic)"
        : "Nghe thử A/B trong RAM (Tối đa 10s · Không lưu đĩa · Chặn rò sang Virtual Cable · Tự nhả Mic ngay khi xong)";
    public string BtnQuickCheckClose => _isEn ? "Close & Wipe RAM" : "Đóng & Xóa RAM";
    public string BtnQuickCheckStart => _isEn ? "1. Countdown 3s & Capture" : "1. Đếm ngược 3s & Thu thử";
    public string BtnQuickCheckFinish => _isEn ? "Finish Early / Cancel" : "Hoàn tất sớm / Dừng";
    public string BtnQuickCheckPlayDry => _isEn ? "Play A — Original (Dry)" : "Nghe bản A — Giọng Gốc (Dry)";
    public string BtnQuickCheckPlayWet => _isEn ? "Play B — Processed (Wet)" : "Nghe bản B — Đã Xử Lý (Wet)";
    public string BtnQuickCheckStopPlay => _isEn ? "Stop Replay" : "Dừng nghe";
    public string BtnQuickCheckSavePreset => _isEn ? "Quick Save as Preset..." : "Lưu nhanh thành Preset...";

    // Tab 1: Voice & Presets
    public string SectionPresets => _isEn ? "Voice Presets" : "Bộ Preset giọng nói";
    public string BadgeModified => _isEn ? "(Modified)" : "(Đã chỉnh)";
    public string SectionDspControls => _isEn ? "Real-Time Studio DSP Rack" : "Tinh chỉnh hiệu ứng DSP thời gian thực";
    public string BtnSaveNewPreset => _isEn ? "Save New" : "Lưu mới";
    public string BtnDuplicatePreset => _isEn ? "Duplicate" : "Nhân bản";
    public string BtnRenamePreset => _isEn ? "Rename" : "Đổi tên";
    public string BtnDeletePreset => _isEn ? "Delete" : "Xóa";
    public string BtnImportPreset => _isEn ? "Import JSON" : "Nhập JSON";
    public string BtnExportPreset => _isEn ? "Export JSON" : "Xuất JSON";
    public string BtnResetAllDsp => _isEn ? "Reset to Preset" : "Khôi phục Preset";

    public string LblInputGain => _isEn ? "Input Gain (-24 to +12 dB):" : "Độ lợi đầu vào (Input Gain):";
    public string LblPitchShift => _isEn ? "Voice Pitch (±12 semitones):" : "Cao độ giọng (Pitch ±12 st):";
    public string LblNoiseGate => _isEn ? "Noise Gate (Background suppressor)" : "Cổng lọc ồn nền (Noise Gate)";
    public string LblDeEsser => _isEn ? "Dynamic De-Esser (Tame harsh 'S' on cheap mics)" : "Khử chói âm gió (De-Esser cho mic phổ thông)";
    public string ChkAutoFormant => _isEn ? "Auto Formant Keep (Anti-Chipmunk pitch)" : "Giữ âm sắc tự nhiên khi đổi Pitch (Chống giọng chuột)";
    public string LblTimbreTilt => _isEn ? "Vocal Timbre (-6 Warm ↔ +6 Bright):" : "Âm sắc Timbre (-6 Ấm dày ↔ +6 Sáng rõ):";
    public string LblCharacterMode => _isEn ? "Voice Character Mode:" : "Âm sắc đặc biệt (Character Mode):";
    public string SectionEq => _isEn ? "3-Band Studio Equalizer (EQ)" : "Bộ cân bằng âm sắc 3 dải (3-Band Studio EQ)";
    public string LblEqLow => _isEn ? "Low (140 Hz)" : "Trầm (Low 140Hz)";
    public string LblEqMid => _isEn ? "Mid (1.2 kHz)" : "Trung (Mid 1.2kHz)";
    public string LblEqHigh => _isEn ? "High (4.2 kHz)" : "Cao (High 4.2kHz)";
    public string SectionCompressor => _isEn ? "Vocal Compressor" : "Nén động lực (Compressor)";
    public string LblCompThreshold => _isEn ? "Threshold:" : "Ngưỡng (Threshold):";
    public string LblCompRatio => _isEn ? "Ratio:" : "Tỷ lệ nén (Ratio):";
    public string SectionSpaceFx => _isEn ? "Spatial Effects (Echo & Reverb)" : "Vang không gian (Echo & Reverb)";
    public string LblEchoWet => _isEn ? "Echo Mix (0–50%):" : "Độ trộn Echo (0–50%):";
    public string LblEchoDelay => _isEn ? "Echo Delay (50–500 ms):" : "Độ trễ Echo (50–500 ms):";
    public string LblEchoFeedback => _isEn ? "Echo Feedback (0–55%):" : "Độ lặp Echo Feedback (0–55%):";
    public string LblReverbWet => _isEn ? "Studio Reverb (0–50%):" : "Độ vang Reverb (0–50%):";

    // Tab 2: Karaoke / Singing
    public string SectionKaraoke => _isEn
        ? "Local Karaoke Backing Player (WAV / MP3 — Drag & Drop supported)"
        : "Nhạc nền Karaoke nội bộ (WAV / MP3 — Hỗ trợ kéo thả tệp)";
    public string BtnPickTrack => _isEn ? "Open Track (.wav/.mp3)..." : "Chọn Nhạc nền (.wav/.mp3)...";
    public string BtnPickLrc => _isEn ? "Load Lyrics (.lrc)..." : "Nạp Lời (.lrc)...";
    public string BtnLoadPracticeTrack => _isEn ? "🎹 C Major Practice + LRC" : "🎹 Nhạc luyện thanh C Major + LRC";
    public string BtnStopTrack => _isEn ? "⏹ Stop" : "⏹ Dừng";
    public string LblBackingVolume => _isEn ? "Backing Track Volume:" : "Âm lượng Nhạc nền:";
    public string ChkBackingToCable => _isEn
        ? "Send backing track to Virtual Cable (Discord/Meet — default OFF)"
        : "Đưa nhạc nền vào Virtual Cable (Discord/Meet — mặc định TẮT)";
    public string ChkBackingToRecord => _isEn
        ? "Mix backing track into WAV Recording (default OFF)"
        : "Trộn nhạc nền cùng giọng hát vào tệp Ghi âm WAV (mặc định TẮT)";

    public string SectionPitchCorrection => _isEn
        ? "Monophonic Singing Pitch Correction"
        : "Chỉnh cao độ giọng hát (Monophonic Pitch Correction)";
    public string PitchCorrectionDesc => _isEn
        ? "Gently nudges voiced notes toward your chosen musical scale in real time (voice only; automatically bypasses breath/unvoiced consonants & backing music)."
        : "Giữ nốt giọng hát theo thang âm thời gian thực (chỉ xử lý giọng hát, tự động bỏ qua âm gió/vô thanh và không can thiệp nhạc nền).";
    public string ChkPitchCorrection => _isEn ? "Enable Monophonic Pitch Correction" : "Bật Chỉnh cao độ đơn âm (Pitch Correction)";
    public string LblMusicalKey => _isEn ? "Root Key:" : "Khóa nhạc (Root Key):";
    public string LblMusicalScale => _isEn ? "Musical Scale:" : "Thang âm (Scale):";
    public string LblCorrectionStrength => _isEn ? "Correction Strength:" : "Độ mạnh hiệu chỉnh (Strength):";
    public string LblCorrectionRetune => _isEn ? "Retune Speed (30–250 ms):" : "Tốc độ hội tụ nốt (Retune 30–250 ms):";
    public string SingingTip => _isEn
        ? "Tip: Wear wired headphones while singing for the lowest round-trip monitoring delay."
        : "Mẹo: Đeo tai nghe có dây khi hát để đạt độ trễ thấp nhất.";

    // Tab 3: Soundboard
    public string SectionSoundboard => _isEn
        ? "Original Studio Soundboard (3 Synthesized Royalty-Free Clips)"
        : "Bảng hiệu ứng âm thanh gốc (3 Original Studio Sounds)";
    public string SoundboardDesc => _isEn
        ? "100% mathematically synthesized original sounds; works offline even when Mic is OFF, bounded to 3 voices + -1 dBFS limiter."
        : "Tổng hợp toán học 100% bản quyền sạch; nghe thử được ngay cả khi tắt Mic, giới hạn 3 luồng đồng thời + Limiter -1 dBFS.";
    public string BtnStopAllSounds => _isEn ? "⏹ Stop All Sounds" : "⏹ Dừng tất cả hiệu ứng";
    public string LblBoardVolume => _isEn ? "Soundboard Volume:" : "Âm lượng Soundboard:";
    public string ChkBoardToCable => _isEn
        ? "Send Soundboard to Virtual Cable (Discord/Meet — default OFF)"
        : "Gửi âm thanh Soundboard sang Virtual Cable (Discord/Meet — mặc định TẮT)";
    public string ChkBoardToRecord => _isEn
        ? "Include Soundboard in WAV Recording (default OFF)"
        : "Ghi âm thanh Soundboard vào tệp Ghi âm WAV (mặc định TẮT)";

    // Tab 4: Recordings, Health Check & Virtual Cable
    public string SectionRecordings => _isEn ? "Your Saved WAV Recordings" : "Bản thu âm WAV của bạn";
    public string BtnChangeRecFolder => _isEn ? "Change Folder..." : "Đổi thư mục lưu...";
    public string BtnOpenRecFolder => _isEn ? "Open in Explorer" : "Mở thư mục";
    public string PartialRecoveryHeader => _isEn
        ? "Unfinished recording (.wav.partial) found from an interrupted session:"
        : "Phát hiện bản thu chưa hoàn tất (.wav.partial) từ phiên bị gián đoạn:";
    public string BtnRecoverWav => _isEn ? "Recover WAV" : "Khôi phục WAV";
    public string BtnPlayStopRec => _isEn ? "▶ Play / Stop" : "▶ Nghe / Dừng";
    public string BtnRevealRecFile => _isEn ? "Reveal" : "Mở tệp";
    public string EmptyRecordingsHint => _isEn
        ? "No recordings yet. Click 'Start Live' then 'Record WAV' to save crystal-clear 48 kHz audio."
        : "Chưa có bản thu nào. Hãy bấm 'Bắt đầu Live' rồi bấm 'Ghi âm WAV' để lưu bản thu 48 kHz.";

    public string SectionHealthCheck => _isEn ? "Audio Route Health Check" : "Kiểm tra sức khỏe đường âm thanh (Health Check)";
    public string SectionVirtualCable => _isEn ? "Virtual Mic Routing (Discord / Google Meet)" : "Kết nối Virtual Mic vào Discord / Google Meet";
    public string ChkVirtualRoute => _isEn
        ? "Enable Virtual Mic Route (Render -> External Virtual Cable)"
        : "Đưa giọng đã xử lý qua đường Virtual Mic (Render -> Virtual Cable)";
    public string BtnAutoPickCable => _isEn ? "Auto-pick CABLE Input" : "Tự chọn CABLE Input";
    public string BtnProbeCable => _isEn ? "Probe CABLE Output Receiver (3.5s)" : "Kiểm tra thu thử CABLE Output (3.5s)";
    public string BtnOpenVbCableUrl => _isEn ? "Open Official VB-CABLE Download Page" : "Mở trang tải VB-CABLE chính thức";

    // Tab 5: Settings
    public string SectionSettings => _isEn ? "System, Appearance & Low-Spec Performance" : "Cài đặt Hệ thống, Giao diện & Hiệu năng";
    public string LblQualityMode => _isEn ? "Performance / Buffer Mode:" : "Chế độ Hiệu năng / Buffer:";
    public string LblTheme => _isEn ? "App Theme:" : "Giao diện (Theme):";
    public string LblLanguage => _isEn ? "Language:" : "Ngôn ngữ (Language):";
    public string LblMonitorVolume => _isEn ? "Headphone Monitor Volume:" : "Âm lượng Nghe thử Tai nghe (Monitor Volume):";
    public string LblGlobalHotkey => _isEn ? "Global Start / Stop Live Hotkey:" : "Phím tắt toàn cục Bắt đầu / Dừng Live:";
    public string LblGlobalMuteHotkey => _isEn ? "Global Master Mute Hotkey (In-Game):" : "Phím tắt toàn cục Tắt tiếng tổng (Khi chơi game):";
    public string ChkMinimizeTray => _isEn
        ? "Minimize to System Tray when closing main window"
        : "Thu nhỏ xuống khay hệ thống (System Tray) khi bấm đóng cửa sổ";
    public string ChkStartWindows => _isEn
        ? "Launch with Windows in safe OFF mode (never auto-opens Mic — default OFF)"
        : "Khởi động cùng Windows ở chế độ OFF an toàn (không tự bật Mic — mặc định TẮT)";
    public string ChkReduceMotion => _isEn
        ? "Reduce UI motion & popup animations"
        : "Giảm hiệu ứng chuyển động giao diện (Reduce Motion)";
    public string BtnBackupSettings => _isEn ? "Backup Settings (.json)..." : "Sao lưu Cài đặt (.json)...";
    public string BtnRestoreSettings => _isEn ? "Restore Settings (.json)..." : "Khôi phục Cài đặt (.json)...";
    public string BtnExportDiagnostics => _isEn ? "Export Redacted Diagnostics (.txt)..." : "Xuất Báo cáo Chẩn đoán ẩn danh (.txt)...";
    public string BtnFactoryReset => _isEn ? "Reset Defaults" : "Đặt lại Mặc định gốc";
    public string ExpanderDiagnostics => _isEn
        ? "Technical Diagnostics & Open-Source Licenses (100% Offline / Zero Telemetry)"
        : "Chẩn đoán kỹ thuật & Bản quyền phần mềm (100% Offline / Zero Telemetry)";

    // Tray Menu
    public string TrayOpen => _isEn ? "Open Voice Studio" : "Mở Voice Studio";
    public string TrayToggleLive => _isEn ? "Start / Stop Live" : "Bắt đầu / Dừng Live";
    public string TrayToggleRecord => _isEn ? "Start / Stop WAV Recording" : "Bắt đầu / Dừng Ghi âm WAV";
    public string TrayToggleMute => _isEn ? "Toggle Master Mute" : "Tắt / Bật tiếng tổng";
    public string TrayExit => _isEn ? "Quit Voice Studio" : "Thoát hẳn ứng dụng";
}
