using System.IO;
using iRacingAssist.Core.Commands;
using iRacingAssist.Core.Config;
using iRacingAssist.Core.Engineer;
using iRacingAssist.Core.Strategy;
using iRacingAssist.Core.Telemetry;
using iRacingAssist.Telemetry;
using iRacingAssist.Voice;
using Serilog;

namespace iRacingAssist.Desktop.Services;

/// <summary>Monta e liga os modulos (injecao de dependencias manual).</summary>
public sealed class AppHost : IDisposable
{
    private readonly ILogger _logger;
    private readonly SwitchableSender _sender = new();
    private readonly ChatMacroLibrary _macros;
    private TelemetryPoller? _poller;
    private bool _isDemo;

    private DateTime _lastElevationCheck = DateTime.MinValue;
    private bool? _simElevated;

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

        _macros = ChatMacroLibrary.Load();
        Memory = new FuelMemoryStore();
        Engineer = new RaceEngineerService(marginLaps: Config.MarginLaps, memory: Memory);
        Commands = new PitCommandDispatcher(_sender, () => Engineer.State, () => _macros);
        Router = new CommandRouter(Engineer, Commands);
        Synth = new WindowsSynthesizer(Config.VoiceName, Config.SpeechVolume, Config.SpeechRate)
        {
            RadioEffectEnabled = Config.RadioEffect,
            BeepsEnabled = Config.RadioBeeps,
        };
        Recognizer = SpeechSupport.CreateRecognizer();
        if (Recognizer is WinRtRecognizer winrt)
        {
            winrt.Diagnostic += message => _logger.Information("STT: {Message}", message);
        }
        _logger.Information("Voz: {SynthStatus} | {SynthVoice} | radio={Radio} beeps={Beeps}", Synth.StatusMessage, Synth.ActiveVoiceName, Config.RadioEffect, Config.RadioBeeps);
        _logger.Information("Reconhecimento: {RecStatus}", Recognizer.StatusMessage);
        _logger.Information("Atalhos de chat do app.ini: {Count} ({Slots})", _macros.Count, string.Join(",", _macros.Slots.Keys.OrderBy(x => x)));

        _isDemo = options.Demo || Config.StartInDemo;
        StartPoller();
    }

    public AppConfig Config { get; }
    public FuelMemoryStore Memory { get; }
    public RaceEngineerService Engineer { get; }
    public PitCommandDispatcher Commands { get; }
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

    /// <summary>true quando o iRacing esta elevado e este app nao (UIPI descarta o broadcast).</summary>
    public bool IsElevationBlocked()
    {
        if (_isDemo) return false;
        var now = DateTime.UtcNow;
        if ((now - _lastElevationCheck).TotalSeconds < 3) return _simElevated == true;
        _lastElevationCheck = now;
        _simElevated = ElevationGuard.IsSimElevated();
        var blocked = _simElevated == true && !ElevationGuard.IsCurrentProcessElevated();
        if (blocked) _logger.Warning("iRacing elevado e app sem elevacao: broadcast bloqueado pelo Windows (UIPI).");
        return blocked;
    }

    private void StartPoller()
    {
        if (_poller is not null)
        {
            _poller.Updated -= OnUpdated;
            _poller.Failed -= OnFailed;
            _poller.Dispose();
        }

        if (!_isDemo) Commands.ClearPending();

        ITelemetrySource source;
        if (_isDemo)
        {
            var simulated = new SimulatedTelemetrySource();
            source = simulated;
            _sender.Inner = simulated;
        }
        else
        {
            source = new IRacingSdkSource();
            _sender.Inner = new IRacingBroadcastSender();
        }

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

        Memory.Save();
        Synth.Dispose();
        Recognizer.Dispose();
        _logger.Information("Encerrando.");
        Log.CloseAndFlush();
    }

    /// <summary>Encaminha os comandos para a fonte atual: simulador interno no demo, broadcast oficial no iRacing.</summary>
    private sealed class SwitchableSender : ICarCommandSender
    {
        public ICarCommandSender? Inner { get; set; }
        public bool IsDemo => Inner?.IsDemo ?? true;
        public bool SendPitCommand(CarCommandKind kind, int value) => Inner?.SendPitCommand(kind, value) ?? false;
        public bool SendChatMacro(int zeroBasedSlot) => Inner?.SendChatMacro(zeroBasedSlot) ?? false;
    }
}
