using System.Windows;
using VoiceStudio.Audio;
using VoiceStudio.Core.Contracts;
using VoiceStudio.Core.Interfaces;
using VoiceStudio.Storage;

namespace VoiceStudio.App;

public partial class App : Application
{
    private SingleInstanceGuard? _instanceGuard;
    private IAudioSession? _audioSession;
    private IAppLogger? _logger;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var smokeExit = e.Args.Any(a => string.Equals(a, "--smoke-exit", StringComparison.OrdinalIgnoreCase));

        _instanceGuard = new SingleInstanceGuard();
        if (!_instanceGuard.TryAcquire())
        {
            // Another instance is already running for this user; exit cleanly without touching hardware.
            Shutdown(0);
            return;
        }

        _logger = new RotatingFileLogger(RotatingFileLogger.GetDefaultLogDirectory());
        var settingsStore = new JsonSettingsStore();
        var loadOutcome = settingsStore.Load(JsonSettingsStore.GetDefaultSettingsPath());

        if (!string.IsNullOrWhiteSpace(loadOutcome.WarningMessage))
        {
            _logger.Warn(loadOutcome.WarningMessage);
        }

        // M0 invariant: never enumerate or activate audio hardware at startup.
        _audioSession = new NullAudioSession();
        _logger.Info($"Voice Studio M0 started in OFF state (schema v{AppSettings.CurrentSchemaVersion}, smokeExit={smokeExit}).");

        var window = new MainWindow(_audioSession, loadOutcome.Settings, smokeExit);
        MainWindow = window;
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            _audioSession?.StopAsync(CancellationToken.None).GetAwaiter().GetResult();
            _audioSession?.Dispose();
            _logger?.Info("Voice Studio exited cleanly.");
        }
        finally
        {
            _instanceGuard?.Dispose();
            base.OnExit(e);
        }
    }
}
