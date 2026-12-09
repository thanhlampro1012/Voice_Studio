using System.Windows;
using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Interfaces;

namespace VoiceStudio.App;

public partial class MainWindow : Window
{
    private readonly IAudioSession _audioSession;
    private readonly bool _smokeExit;

    public MainWindow(IAudioSession audioSession, AppSettings settings, bool smokeExit = false)
    {
        InitializeComponent();
        _audioSession = audioSession;
        _smokeExit = smokeExit;

        EngineStateText.Text = $"{_audioSession.State.ToString().ToUpperInvariant()} — Tắt";
        SettingsSummaryText.Text =
            $"Preset mặc định: {settings.PresetId} | Chế độ chất lượng: {settings.Quality} | Ngôn ngữ: {settings.Language}";

        ContentRendered += OnMainWindowContentRendered;
    }

    private void OnMainWindowContentRendered(object? sender, EventArgs e)
    {
        ContentRendered -= OnMainWindowContentRendered;
        if (_smokeExit)
        {
            Dispatcher.BeginInvoke(Close);
        }
    }

    private void OnExitClicked(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
