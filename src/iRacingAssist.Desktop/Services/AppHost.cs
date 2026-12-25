using System.IO;
using iRacingAssist.AI;
using iRacingAssist.Core.Alerts;
using iRacingAssist.Core.Analysis;
using iRacingAssist.Core.Commands;
using iRacingAssist.Core.Config;
using iRacingAssist.History;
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
    private readonly LapHistoryStore? _history;
    private LlmOptions? _llmOptions;
    private LapRecorder _recorder = new();
    private long? _historySessionId;
    private string _historySessionKey = "";
    private readonly ChatMacroLibrary _macros;
    private TelemetryPoller? _poller;
    private bool _isDemo;
    private readonly double _timeScale;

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
        InputDevices = AudioDevices.Capture();
        OutputDevices = AudioDevices.Playback();
        var inputNumber = AudioDevices.ResolveNumber(InputDevices, Config.InputDevice);
        var outputNumber = AudioDevices.ResolveNumber(OutputDevices, Config.OutputDevice);
        InputDeviceName = AudioDevices.NameOf(InputDevices, inputNumber);
        OutputDeviceName = AudioDevices.NameOf(OutputDevices, outputNumber);

        Memory = new FuelMemoryStore();
        Engineer = new RaceEngineerService(marginLaps: Config.MarginLaps, memory: Memory);
        Commands = new PitCommandDispatcher(_sender, () => Engineer.State, () => _macros);
        Router = new CommandRouter(Engineer, Commands);

        if (Config.LlmEnabled)
        {
            var provider = string.Equals(Config.LlmProvider, "ollama", StringComparison.OrdinalIgnoreCase)
                ? LlmProvider.Ollama
                : LlmProvider.OpenAiCompatible;
            _llmOptions = new LlmOptions
            {
                Provider = provider,
                Endpoint = string.IsNullOrWhiteSpace(Config.LlmEndpoint) ? "http://localhost:8081/v1" : Config.LlmEndpoint,
                Model = Config.LlmModel ?? "",
                TimeoutMs = Math.Clamp(Config.LlmTimeoutMs, 500, 60000),
            };
            ILlmClient client = provider == LlmProvider.Ollama
                ? new OllamaLlmClient(_llmOptions)
                : new OpenAiCompatibleLlmClient(_llmOptions);
            Ai = new AiAssistant(Router, client, message => _logger.Information("IA: {Message}", message), _llmOptions.MaxActions);
        }

        AiStatusShort = Config.LlmEnabled
            ? $"IA local: {(_llmOptions!.Model.Length > 0 ? _llmOptions.Model : "modelo do servidor")} ({_llmOptions.Endpoint})"
            : "IA local: desligada";
        AiStatusText = Config.LlmEnabled
            ? $"IA ativa · provedor {_llmOptions!.Provider} · {_llmOptions.Endpoint} · modelo {(_llmOptions.Model.Length > 0 ? _llmOptions.Model : "(primeiro do servidor)")} · timeout {_llmOptions.TimeoutMs} ms"
            : "IA local desligada. Para ativar: \"LlmEnabled\": true no configuracoes.json (LlmEndpoint/LlmProvider/LlmModel).";
        Synth = new WindowsSynthesizer(Config.VoiceName, Config.SpeechVolume, Config.SpeechRate)
        {
            RadioEffectEnabled = Config.RadioEffect,
            BeepsEnabled = Config.RadioBeeps,
            OutputDeviceNumber = outputNumber,
        };

        var modelFile = string.IsNullOrWhiteSpace(Config.WhisperModel) ? WhisperRecognizer.DefaultModelFileName : Config.WhisperModel;
        var modelPath = Path.Combine(WhisperRecognizer.DefaultModelsDirectory, modelFile);
        Recognizer = SpeechSupport.CreateRecognizer(modelPath, inputNumber, message => _logger.Information("STT: {Message}", message), out var engine);
        RecognizerEngine = engine;
        _logger.Information("Dispositivos: entrada={Input} saida={Output} | audio: {InCount} mic(s), {OutCount} saida(s)",
            InputDeviceName, OutputDeviceName, InputDevices.Count - 1, OutputDevices.Count - 1);
        _logger.Information("Voz: {SynthStatus} | {SynthVoice} | radio={Radio} beeps={Beeps}", Synth.StatusMessage, Synth.ActiveVoiceName, Config.RadioEffect, Config.RadioBeeps);
        _logger.Information("Reconhecimento: {RecStatus}", Recognizer.StatusMessage);
        _logger.Information("Atalhos de chat do app.ini: {Count} ({Slots})", _macros.Count, string.Join(",", _macros.Slots.Keys.OrderBy(x => x)));

        if (Config.HistoryEnabled)
        {
            try
            {
                _history = new LapHistoryStore();
                _logger.Information("IA local: {Status}", AiStatusShort);
        _logger.Information("Histórico: {Path}", _history.DatabasePath);
            }
            catch (Exception ex)
            {
                _logger.Warning(ex, "Histórico indisponível; seguindo sem gravar voltas");
            }
        }

        Ptt = new PushToTalkService();
        var parsedBinding = PttBinding.Parse(Config.PttBinding);
        Ptt.ApplyBinding(parsedBinding.Kind != PttKind.None ? parsedBinding : PttBinding.Default);
        if (string.IsNullOrWhiteSpace(Config.PttBinding))
        {
            Config.PttBinding = PttBinding.Default.Serialize();
            Config.Save();
        }

        Ptt.Install();
        _logger.Information("Push-to-talk: {Binding}", Ptt.Binding.Display);

        _timeScale = options.TimeScale;
        _isDemo = options.Demo || Config.StartInDemo;
        StartPoller();
    }

    public AppConfig Config { get; }
    public FuelMemoryStore Memory { get; }
    public RaceEngineerService Engineer { get; }
    public RaceAlertManager Alerts { get; } = new();

    /// <summary>Perfis de volta da sessao atual (alimentado na thread do poller).</summary>
    public LapRecorder Recorder => _recorder;
    public LapHistorySummary HistorySummary { get; private set; } = new();
    public event Action<LapRecord>? LapRecorded;
    public SpeechScheduler Scheduler { get; } = new();
    public PitCommandDispatcher Commands { get; }
    public CommandRouter Router { get; }

    /// <summary>Assistente hibrido (deterministico primeiro, IA local como reserva). Null quando LlmEnabled=false.</summary>
    public AiAssistant? Ai { get; }
    public string AiStatusShort { get; } = "IA local: desligada";
    public string AiStatusText { get; } = "";
    public ISpeechSynthesizer Synth { get; }
    public ISpeechRecognizer Recognizer { get; }
    public ILogger Logger => _logger;
    public PushToTalkService Ptt { get; }
    public IReadOnlyList<AudioDevice> InputDevices { get; }
    public IReadOnlyList<AudioDevice> OutputDevices { get; }
    public string InputDeviceName { get; private set; }
    public string OutputDeviceName { get; private set; }
    public string RecognizerEngine { get; }
    public bool InputDeviceSelectable => Recognizer is WhisperRecognizer;

    /// <summary>Troca o microfone (cicla a lista). O reconhecedor do Windows nao aceita escolha: so o Whisper aplica.</summary>
    public void CycleInputDevice(int direction)
    {
        var index = IndexOfDevice(InputDevices, InputDeviceName);
        index = (index + direction + InputDevices.Count) % InputDevices.Count;
        var device = InputDevices[index];
        InputDeviceName = device.Name;
        Config.InputDevice = device.Number == AudioDevices.SystemDefault ? "" : device.Name;
        Config.Save();

        if (Recognizer is WhisperRecognizer whisper)
        {
            if (whisper.IsListening) whisper.Stop();
            whisper.SetInputDevice(device.Number);
        }

        _logger.Information("Microfone selecionado: {Name} (numero {Number})", device.Name, device.Number);
    }

    /// <summary>Salva e aplica a ligacao do push-to-talk (tecla ou botao do volante).</summary>
    public void SetPttBinding(PttBinding binding)
    {
        Config.PttBinding = binding.Serialize();
        Config.Save();
        Ptt.ApplyBinding(binding);
        _logger.Information("Push-to-talk definido: {Binding} ({Raw})", binding.Display, binding.Serialize());
    }

    public void CycleOutputDevice(int direction)
    {
        var index = IndexOfDevice(OutputDevices, OutputDeviceName);
        index = (index + direction + OutputDevices.Count) % OutputDevices.Count;
        var device = OutputDevices[index];
        OutputDeviceName = device.Name;
        Config.OutputDevice = device.Number == AudioDevices.SystemDefault ? "" : device.Name;
        Config.Save();
        Synth.OutputDeviceNumber = device.Number;
        _logger.Information("Saída de voz selecionada: {Name} (numero {Number})", device.Name, device.Number);
    }

    private static int IndexOfDevice(IReadOnlyList<AudioDevice> devices, string name)
    {
        for (var i = 0; i < devices.Count; i++)
        {
            if (string.Equals(devices[i].Name, name, StringComparison.OrdinalIgnoreCase)) return i;
        }

        return 0;
    }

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
            var simulated = new SimulatedTelemetrySource(_timeScale);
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

    private void OnUpdated(TelemetrySnapshot snapshot)
    {
        if (Config.HistoryEnabled)
        {
            try
            {
                TrackHistory(snapshot);
            }
            catch (Exception ex)
            {
                _logger.Warning(ex, "Falha ao gravar o histórico da volta");
            }
        }

        SnapshotArrived?.Invoke(snapshot);
    }

    /// <summary>Grava cada volta fechada no SQLite e mantem vivo o recorder da sessao (roda na thread do poller).</summary>
    private void TrackHistory(TelemetrySnapshot snapshot)
    {
        if (snapshot.Mode == SourceMode.Disconnected)
        {
            CloseHistorySession();
            return;
        }

        var key = $"{snapshot.Mode}|{snapshot.TrackName}|{snapshot.CarName}|{snapshot.SessionKind}";
        if (key != _historySessionKey)
        {
            CloseHistorySession();
            _historySessionKey = key;
            _recorder = new LapRecorder(snapshot.SectorStartPcts);
            _historySessionId = _history?.StartSession(DateTimeOffset.Now, snapshot.TrackName, snapshot.CarName,
                snapshot.SessionKind.ToString(), snapshot.Mode.ToString());
            RefreshHistorySummary(snapshot);
            _logger.Information("Histórico: sessão iniciada ({Key}) id={Id}", key, _historySessionId);
        }

        var lap = _recorder.Observe(snapshot);
        if (lap is null) return;

        if (_history is not null && _historySessionId is { } id)
        {
            _history.SaveLap(id, lap);
        }

        RefreshHistorySummary(snapshot);
        LapRecorded?.Invoke(lap);
        _logger.Information("Volta gravada: #{Number} {Time} s válida={Valid} combustível={Fuel}",
            lap.LapNumber, lap.LapTimeSec, lap.Valid, lap.FuelUsedLiters);
    }

    private void RefreshHistorySummary(TelemetrySnapshot snapshot)
    {
        if (_history is null)
        {
            HistorySummary = new LapHistorySummary();
            return;
        }

        try
        {
            HistorySummary = _history.Summary(snapshot.CarName, snapshot.TrackName);
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "Falha ao consultar o histórico");
        }
    }

    private void CloseHistorySession()
    {
        if (_historySessionId is { } id && _history is not null)
        {
            var laps = _recorder.Laps;
            var best = laps.Where(l => l.Valid && l.LapTimeSec > 0).Select(l => (double?)l.LapTimeSec).Min();
            try
            {
                _history.EndSession(id, DateTimeOffset.Now, laps.Count, best);
            }
            catch (Exception ex)
            {
                _logger.Warning(ex, "Falha ao encerrar a sessão no histórico");
            }
        }

        _historySessionId = null;
        _historySessionKey = "";
    }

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

        CloseHistorySession();
        _history?.Dispose();
        Memory.Save();
        Ptt.Dispose();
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
