using VoiceStudio.App.ViewModels;

namespace VoiceStudio.App.Services;

/// <summary>
/// Mọi chữ trên giao diện, tiếng Việt trước, tiếng Anh sau. Đổi ngôn ngữ là đổi ngay, không cần mở lại.
/// Viết như đang nói với người dùng: không thuật ngữ, không chữ viết tắt.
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


    // Thẻ
    public string TabVoice => _isEn ? "Voice" : "Giọng";
    public string TabSinging => _isEn ? "Sing" : "Hát";
    public string TabSoundboard => _isEn ? "Sounds" : "Tiếng động";
    public string TabRecordings => _isEn ? "Recordings" : "Bản thu";
    public string TabCalls => _isEn ? "Calls" : "Gọi nhóm";
    public string TabSettings => _isEn ? "Settings" : "Cài đặt";

    // Sân khấu
    public string BtnStartLive => _isEn ? "Turn mic on" : "Bật mic";
    public string BtnStopLive => _isEn ? "Turn mic off" : "Tắt mic";
    public string BtnRecord => _isEn ? "Record" : "Ghi âm";
    public string BtnStopRecord => _isEn ? "Stop" : "Dừng ghi";
    public string BtnTry => _isEn ? "Try 10 seconds" : "Thử 10 giây";
    public string BtnMute => _isEn ? "Mute" : "Im lặng";
    public string BtnHearMyself => _isEn ? "Hear myself" : "Nghe giọng mình";
    public string BtnBypass => _isEn ? "Original" : "Giọng gốc";
    public string TipBypass => _isEn ? "Skip the effect for a moment to compare (Ctrl+B)" : "Tạm bỏ hiệu ứng để so với giọng gốc (Ctrl+B)";
    public string TipMute => _isEn ? "Stop every sound going out (Ctrl+M)" : "Không cho tiếng nào đi ra (Ctrl+M)";
    public string TipRecord => _isEn ? "Record your changed voice to a WAV file (Ctrl+R)" : "Ghi giọng đã đổi thành tệp WAV (Ctrl+R)";
    public string TipTry => _isEn ? "Say something and hear it back. Nothing is saved." : "Nói một câu rồi nghe lại ngay. Không lưu vào máy.";
    public string FaceName => _isEn ? "Voice face" : "Gương mặt chỉnh giọng";
    public string FaceHelp => _isEn ? "Up and down change pitch, left and right change warmth, Home resets" : "Mũi tên lên xuống đổi cao thấp, trái phải đổi ấm hay sáng, phím Home trả về như cũ";
    public string BtnTryDone => _isEn ? "Done talking" : "Nói xong rồi";
    public string BtnTryCancel => _isEn ? "Cancel" : "Thôi";
    public string BtnTryDry => _isEn ? "My real voice" : "Giọng thật";
    public string BtnTryWet => _isEn ? "Changed voice" : "Giọng đổi";
    public string BtnTryAgain => _isEn ? "Say it again" : "Nói lại";
    public string BtnTryClose => _isEn ? "Done" : "Xong";

    // Chân cửa sổ
    public string LblMic => _isEn ? "Mic" : "Mic";
    public string LblHeadphones => _isEn ? "Headphones" : "Tai nghe";
    public string TipRefresh => _isEn ? "Look for devices again (F5)" : "Tìm lại thiết bị (F5)";

    // Lời chào lần đầu
    public string HelloTitle => _isEn ? "First time here? Three things" : "Lần đầu mở, làm ba việc này là xong";
    public string Hello1 => _isEn ? "Pick a face below." : "Chọn một gương mặt bên dưới.";
    public string Hello2 => _isEn ? "Press Try 10 seconds, say something, hear it back." : "Bấm Thử 10 giây, nói một câu rồi nghe lại.";
    public string Hello3 => _isEn ? "Happy with it? Turn the mic on. It stays off until you do." : "Ưng rồi thì bấm Bật mic. Chưa bấm thì mic vẫn tắt.";
    public string BtnGotIt => _isEn ? "Got it" : "Đã hiểu";

    // Giọng
    public string SectionTune => _isEn ? "Shape it" : "Chỉnh giọng";
    public string BtnRevert => _isEn ? "Undo changes" : "Về như cũ";
    public string BtnSaveVoice => _isEn ? "Save as a new voice" : "Lưu thành giọng mới";
    public string MenuMore => _isEn ? "More" : "Thêm";
    public string MenuRename => _isEn ? "Rename this voice" : "Đổi tên giọng này";
    public string MenuDuplicate => _isEn ? "Duplicate this voice" : "Nhân đôi giọng này";
    public string MenuDelete => _isEn ? "Delete this voice" : "Xóa giọng này";
    public string MenuImport => _isEn ? "Open a voice file…" : "Mở tệp giọng…";
    public string MenuExport => _isEn ? "Save voice to a file…" : "Lưu giọng ra tệp…";
    public string LblPitch => _isEn ? "Pitch" : "Cao thấp";
    public string LblTone => _isEn ? "Warm or bright" : "Ấm hay sáng";
    public string LblGain => _isEn ? "Loudness" : "Độ to";
    public string SectionClean => _isEn ? "Clean up" : "Dọn tiếng";
    public string ChkGate => _isEn ? "Cut background noise" : "Lọc tiếng ồn";
    public string ChkGateHelp => _isEn ? "Fans, traffic and keys stay out while you are quiet." : "Quạt, xe cộ, bàn phím bớt lọt vào lúc bạn không nói.";
    public string LblGate => _isEn ? "Cut below" : "Lọc từ mức";
    public string ChkDeEsser => _isEn ? "Soften hissing" : "Bớt tiếng xì";
    public string ChkDeEsserHelp => _isEn ? "S sounds are less sharp." : "Chữ s, x nghe đỡ chói.";
    public string ChkFormant => _isEn ? "Keep my character" : "Giữ chất giọng";
    public string ChkFormantHelp => _isEn ? "Change pitch without sounding warped." : "Đổi cao thấp mà nghe vẫn ra người, không bị méo.";
    public string SectionSpace => _isEn ? "Space" : "Không gian";
    public string LblReverb => _isEn ? "Room" : "Vang phòng";
    public string LblEcho => _isEn ? "Echo" : "Tiếng dội";
    public string LblEchoDelay => _isEn ? "Echo after" : "Dội sau";
    public string SectionDeep => _isEn ? "Fine tuning" : "Chỉnh sâu hơn";
    public string LblCharacter => _isEn ? "Style" : "Kiểu giọng";
    public string LblEqLow => _isEn ? "Bass" : "Tiếng trầm";
    public string LblEqMid => _isEn ? "Middle" : "Tiếng giữa";
    public string LblEqHigh => _isEn ? "Treble" : "Tiếng cao";
    public string LblCompRatio => _isEn ? "Hold back peaks" : "Ghìm tiếng to";
    public string LblCompThreshold => _isEn ? "Hold back from" : "Ghìm từ mức";
    public string LblEchoFeedback => _isEn ? "Echo repeats" : "Dội lặp lại";

    // Hát
    public string BtnPickTrack => _isEn ? "Open music…" : "Mở nhạc…";
    public string BtnPickLrc => _isEn ? "Open lyrics…" : "Mở lời…";
    public string BtnPractice => _isEn ? "Practice tune" : "Nhạc tập hát";
    public string BtnStopTrack => _isEn ? "Back to start" : "Về đầu bài";
    public string SingDropHint => _isEn ? "You can also drop a WAV or MP3 file here, or an LRC lyrics file." : "Kéo tệp nhạc WAV, MP3 hoặc tệp lời LRC thả vào đây cũng được.";
    public string LblBackingVolume => _isEn ? "Music volume" : "Nhạc to nhỏ";
    public string ChkBackingToRecord => _isEn ? "Record the music too" : "Thu cả nhạc vào bản ghi";
    public string ChkBackingToCable => _isEn ? "Let the call hear the music" : "Cho người trong cuộc gọi nghe nhạc";
    public string SectionNotes => _isEn ? "Your notes" : "Nốt bạn đang hát";
    public string ChkCorrection => _isEn ? "Pull my voice onto the note" : "Kéo giọng về đúng nốt";
    public string ChkCorrectionHelp => _isEn ? "A gentle nudge when you drift. Only your voice, never the music." : "Lệch một chút thì máy đỡ. Chỉ tác động lên giọng, không đụng tới nhạc.";
    public string LblKey => _isEn ? "Key" : "Tông";
    public string LblScale => _isEn ? "Scale" : "Điệu";
    public string LblStrength => _isEn ? "Strength" : "Kéo mạnh";
    public string LblRetune => _isEn ? "Takes" : "Kéo trong";

    // Tiếng động
    public string BtnAddSound => _isEn ? "Add your own" : "Thêm tiếng của bạn";
    public string BtnStopSounds => _isEn ? "Stop all" : "Dừng hết";
    public string SoundsHint => _isEn ? "Number keys work too. Your own sounds can be up to 10 seconds." : "Bấm phím số cũng được. Tiếng tự thêm dài tối đa 10 giây.";
    public string LblBoardVolume => _isEn ? "Volume" : "To nhỏ";
    public string ChkBoardToRecord => _isEn ? "Record the sounds too" : "Thu cả tiếng động vào bản ghi";
    public string ChkBoardToCable => _isEn ? "Let the call hear them" : "Cho người trong cuộc gọi nghe";
    public string RemoveSound => _isEn ? "Remove this sound" : "Bỏ tiếng này";

    // Bản thu
    public string BtnConvertFile => _isEn ? "Change the voice in a file…" : "Đổi giọng một tệp…";
    public string BtnOpenRecFolder => _isEn ? "Open folder" : "Mở thư mục";
    public string BtnChangeRecFolder => _isEn ? "Change folder…" : "Đổi chỗ lưu…";
    public string EmptyRecordings => _isEn ? "No recordings yet" : "Chưa có bản thu nào";
    public string EmptyRecordingsHint => _isEn ? "Press Record on the left to capture your changed voice. Or drop a WAV or MP3 file here to change its voice." : "Bấm Ghi âm ở bên trái để thu giọng đã đổi. Hoặc kéo một tệp WAV, MP3 thả vào đây để đổi giọng cho nó.";
    public string BtnCancel => _isEn ? "Stop" : "Dừng";
    public string PartialTitle => _isEn ? "Last time things stopped midway. One take was left unfinished." : "Lần trước máy tắt giữa chừng, còn một bản thu dở.";
    public string BtnRecover => _isEn ? "Recover it" : "Cứu lại";
    public string BtnDiscard => _isEn ? "Discard" : "Bỏ đi";
    public string MenuRenameRec => _isEn ? "Rename" : "Đổi tên";
    public string MenuReveal => _isEn ? "Show in folder" : "Xem trong thư mục";
    public string MenuDeleteRec => _isEn ? "Delete" : "Xóa";
    public string TipPlay => _isEn ? "Play" : "Nghe";
    public string TipStop => _isEn ? "Stop" : "Dừng";

    // Gọi nhóm
    public string CallsTitle => _isEn ? "Use this voice on calls" : "Dùng giọng này khi gọi";
    public string CallsIntro => _isEn ? "Discord, Meet and Zoom only listen to a mic. A virtual cable pretends to be that mic and carries your changed voice." : "Discord, Meet hay Zoom chỉ nhận tiếng từ một cái mic. Dây cáp ảo giả làm cái mic đó và chuyển giọng đã đổi sang.";
    public string ChkSendToCall => _isEn ? "Send my voice to the call" : "Gửi giọng vào cuộc gọi";
    public string LblCable => _isEn ? "Through" : "Đi qua";
    public string StepsTitle => _isEn ? "How to" : "Cách làm";
    public string BtnPickCable => _isEn ? "Pick it for me" : "Chọn giúp tôi";
    public string BtnProbeCable => _isEn ? "Test the cable" : "Thử cáp";
    public string BtnGetCable => _isEn ? "Go to the VB-CABLE site" : "Tới trang tải VB-CABLE";

    // Cài đặt
    public string LblTheme => _isEn ? "Background" : "Nền";
    public string LblLanguage => _isEn ? "Language" : "Ngôn ngữ";
    public string LblQuality => _isEn ? "Processing" : "Cách xử lý";
    public string QualityHelp => _isEn ? "Fast follows your speech closely. Steady avoids stutter on slow computers." : "Nhanh thì nghe sát lời nói hơn. Chắc chắn thì đỡ khựng trên máy yếu.";
    public string LblMonitorVolume => _isEn ? "Headphones" : "Tai nghe to nhỏ";
    public string SectionShortcuts => _isEn ? "Shortcuts that work anywhere" : "Phím tắt dùng ở mọi nơi";
    public string LblHotkeyLive => _isEn ? "Mic on or off" : "Bật tắt mic";
    public string LblHotkeyMute => _isEn ? "Mute" : "Im lặng";
    public string SectionWindow => _isEn ? "Window" : "Cửa sổ";
    public string ChkTray => _isEn ? "Closing keeps it next to the clock" : "Bấm đóng thì thu xuống cạnh đồng hồ";
    public string ChkStartup => _isEn ? "Open with Windows" : "Mở cùng Windows";
    public string ChkStartupHelp => _isEn ? "The mic stays off when it opens." : "Mở lên thì mic vẫn tắt.";
    public string ChkReduceMotion => _isEn ? "Less movement" : "Bớt chuyển động";
    public string SectionHealth => _isEn ? "How things look" : "Máy đang thế nào";
    public string BtnReport => _isEn ? "Save a problem report…" : "Lưu báo cáo lỗi…";
    public string SectionData => _isEn ? "Your settings" : "Cài đặt của bạn";
    public string BtnBackup => _isEn ? "Back up…" : "Sao lưu…";
    public string BtnRestore => _isEn ? "Open a backup…" : "Mở bản sao lưu…";
    public string BtnReset => _isEn ? "Start over" : "Đặt lại từ đầu";
    public string BtnExit => _isEn ? "Quit" : "Thoát hẳn";
    public string AboutText => _isEn ? "Runs entirely on your computer and sends nothing anywhere. Open source under the MIT license. Audio by NAudio, type set in Paytone One and K2D." : "Chạy hoàn toàn trên máy bạn, không gửi tiếng hay dữ liệu đi đâu. Mã nguồn mở theo giấy phép MIT. Âm thanh dùng NAudio, chữ dùng Paytone One và K2D.";

    // Khay hệ thống
    public string TrayOpen => _isEn ? "Open Voice Studio" : "Mở Voice Studio";
    public string TrayToggleLive => _isEn ? "Mic on or off" : "Bật hoặc tắt mic";
    public string TrayToggleRecord => _isEn ? "Record or stop" : "Ghi hoặc dừng ghi";
    public string TrayToggleMute => _isEn ? "Mute" : "Im lặng";
    public string TrayExit => _isEn ? "Quit" : "Thoát hẳn";
}
