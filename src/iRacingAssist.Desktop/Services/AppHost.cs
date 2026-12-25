using System.IO;
using iRacingAssist.Core.Commands;
using iRacingAssist.Core.Config;
using iRacingAssist.Core.Engineer;
using iRacingAssist.Core.Telemetry;
using iRacingAssist.Telemetry;
using iRacingAssist.Voice;
using Serilog;

namespace iRacingAssist.Desktop.Services;

/// <summary>Monta e liga os modulos (injecao de dependencias manual do MVP).</summary>
public sealed class AppHost : IDisposable
{
    private readonly ILogger _logger;
    private TelemetryPoller? _poller;
    private bool _isDemo;

    public AppHost(StartOptions options)
    {
        Config = AppConfig.Load();

        var logDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "iRacingAssistAI", "logs");
        Directory.CreateDirectory(logDir);
        _logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .WriteTo.File(Path.Combine(logDir, "app-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 7,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {Message:lj}{NewLine}{Exception}")
            .CreateLogger();

        Config.Save();
        _logger.Information("Iniciando iRacing Assist AI. Demo={Demo} Margem={Margin}", options.Demo, Config.MarginLaps);

        Engineer = new RaceEngineerService(marginLaps: Config.MarginLaps);
        Router = new CommandRouter(Engineer);
        Synth = new WindowsSynthesizer(Config.VoiceName, Config.SpeechVolume, Config.SpeechRate);
        Recognizer = new WindowsRecognizer();
        _logger.Information("Voz: {SynthStatus} | {SynthVoice}", Synth.StatusMessage, Synth.ActiveVoiceName);
        _logger.Information("Reconhecimento: {RecStatus}", Recognizer.StatusMessage);

        _isDemo = options.Demo || Config.StartInDemo;
        StartPoller();
    }

    public AppConfig Config { get; }
    public RaceEngineerService Engineer { get; }
    public CommandRouter Router { get; }
    public ISpeechSynthesizer Synth { get; }
    public ISpeechRecognizer Recognizer { get; }
    public ILogger Logger => _logger;

    public event Action<TelemetrySnapshot>? SnapshotArrived;
    public event Action<Exception>? PollerFailed;

    public void ToggleDemo()
    {
        _isDemo = !_isDemo;
        StartPoller();
    }

    private void StartPoller()
    {
        if (_poller is not null)
        {
            _poller.Updated -= OnUpdated;
            _poller.Failed -= OnFailed;
            _poller.Dispose();
        }

        ITelemetrySource source = _isDemo ? new SimulatedTelemetrySource() : new IRacingSdkSource();
        _poller = new TelemetryPoller(source, 100);
        _poller.Updated += OnUpdated;
        _poller.Failed += OnFailed;
        _poller.Start();
        _logger.Information("Fonte de telemetria: {Mode}", source.Mode);
    }

    private void OnUpdated(TelemetrySnapshot snapshot) => SnapshotArrived?.Invoke(snapshot);

    private void OnFailed(Exception ex)
    {
        _logger.Error(ex, "Falha ao ler telemetria");
        PollerFailed?.Invoke(ex);
    }

    public void Dispose()
    {
        if (_poller is not null)
        {
            _poller.Updated -= OnUpdated;
            _poller.Failed -= OnFailed;
            _poller.Dispose();
        }

        Synth.Dispose();
        Recognizer.Dispose();
        _logger.Information("Encerrando.");
        Log.CloseAndFlush();
    }
}
