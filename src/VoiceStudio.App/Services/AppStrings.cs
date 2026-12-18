using VoiceStudio.App.ViewModels;

namespace VoiceStudio.App.Services;

/// <summary>
/// Runtime switchable Vietnamese (mandatory default) & English UI localization resource model (F-V09).
/// </summary>
public sealed class AppStrings : ObservableObject
{
    private bool _isEn;

    public string CurrentLanguage => _isEn ? "en" : "vi";

    public void SetLanguage(string? code)
    {
        var nextEn = string.Equals(code?.Trim(), "en", StringComparison.OrdinalIgnoreCase);
        if (_isEn == nextEn)
        {
            return;
        }

        _isEn = nextEn;
        OnPropertyChanged(string.Empty); // Refresh all bound localized labels immediately
    }

    public string TabVoice => _isEn ? "Voice" : "Giọng nói";
    public string TabSinging => _isEn ? "Singing / Karaoke" : "Karaoke / Hát";
    public string TabSoundboard => _isEn ? "Soundboard" : "Soundboard";
    public string TabRecordings => _isEn ? "Recordings & Routes" : "Bản thu & Kết nối";
    public string TabSettings => _isEn ? "Settings" : "Cài đặt";

    public string BtnStartLive => _isEn ? "Start Live" : "Bắt đầu Live";
    public string BtnStopLive => _isEn ? "Stop Live" : "Dừng Live";
    public string BtnQuickCheck => _isEn ? "Quick Check A/B (10s)" : "Nghe thử A/B (10s)";
    public string BtnRecord => _isEn ? "Record WAV" : "Ghi âm WAV";
    public string BtnStopRecord => _isEn ? "Stop Rec" : "Dừng ghi";
    public string BtnMasterMute => _isEn ? "Master Mute" : "Tắt tiếng tổng";
    public string BtnRefreshDevices => _isEn ? "Refresh" : "Làm mới";

    public string LblInputMic => _isEn ? "Input Mic:" : "Mic đầu vào:";
    public string LblMonitorOut => _isEn ? "Monitor Headphones:" : "Tai nghe nghe thử:";
    public string LblMonitorToggle => _isEn ? "Monitor" : "Nghe thử";
    public string LblMicMute => _isEn ? "Mute Mic" : "Tắt Mic";
    public string LblBypass => _isEn ? "A/B Bypass (Dry)" : "Bỏ qua hiệu ứng (Gốc)";

    public string OnboardingTitle => _isEn
        ? "Quick 60-Second Setup (Microphone stays OFF until you click Start or Quick Check):"
        : "Bắt đầu nhanh trong 60 giây (Mic luôn TẮT cho tới khi bạn bấm Bắt đầu hoặc Nghe thử A/B):";

    public string OnboardingSteps => _isEn
        ? "1. Choose Input Mic   ->   2. Run Quick Check A/B (10s)   ->   3. Pick Headphones (optional)   ->   4. Select Preset & Record / Live"
        : "1. Chọn Mic đầu vào   ->   2. Bấm Nghe thử A/B (10 giây)   ->   3. Chọn Tai nghe nếu muốn Monitor   ->   4. Chọn Preset & Ghi âm / Live";

    public string BtnDismissOnboarding => _isEn ? "Got it / Skip" : "Đã hiểu / Bỏ qua";

    public string SectionPresets => _isEn ? "Voice Presets" : "Bộ Preset giọng nói";
    public string SectionDspControls => _isEn ? "Real-Time Studio DSP Controls" : "Tinh chỉnh hiệu ứng DSP thời gian thực";
    public string BtnSaveNewPreset => _isEn ? "Save New" : "Lưu mới";
    public string BtnDuplicatePreset => _isEn ? "Duplicate" : "Nhân bản";
    public string BtnRenamePreset => _isEn ? "Rename" : "Đổi tên";
    public string BtnDeletePreset => _isEn ? "Delete" : "Xóa";
    public string BtnImportPreset => _isEn ? "Import JSON" : "Nhập JSON";
    public string BtnExportPreset => _isEn ? "Export JSON" : "Xuất JSON";
    public string BtnResetAllDsp => _isEn ? "Reset to Preset" : "Khôi phục Preset";
}
