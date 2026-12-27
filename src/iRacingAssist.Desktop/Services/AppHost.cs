using System.IO;
using iRacingAssist.AI;
using iRacingAssist.Core.Alerts;
using iRacingAssist.Core.Coaching;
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
    private LapHistoryStore? _history;
    private LlmOptions? _llmOptions;
    private LapRecorder _recorder = new();
    private long? _historySessionId;
    private string _historySessionKey = "";
    private readonly ChatMacroLibrary _macros;

    /// <summary>Histórico em SQLite (sessões, voltas, curvas e traços) — usado pela janela Relatórios.</summary>
    public LapHistoryStore? History => _history;

    /// <summary>Curvas silenciadas do coach ("essa curva e meu jeito"), por pista (SQLite quando ha historico).</summary>
    public ICoachPreferences CoachPreferences { get; private set; } = new InMemoryCoachPreferences();

    /// <summary>Aplica o plano de corrida no box (marca a próxima parada e re-marca após cada parada).</summary>
    public PlanAutoApplier PlanAuto { get; }

    /// <summary>Atalhos de chat lidos do app.ini (usados tambem pela janela "Comandos validos").</summary>
    public ChatMacroLibrary Macros => _macros;
    private TelemetryPoller? _poller;
    private bool _isDemo;
    private readonly double _timeScale;

    private DateTime _lastElevationCheck = DateTime.MinValue;
    private bool? _simElevated;

    public AppHost(StartOptions options)
    {
        Config = AppConfig.Load();

        var logDir = Path.Combine(
            iRacingAssist.Core.Config.AppPaths.LogsDirectory);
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
        Alerts.SpotterEnabled = Config.SpotterEnabled;
        Engineer = new RaceEngineerService(marginLaps: Config.MarginLaps, memory: Memory)
        {
            PitLossSeconds = Config.PitLossSeconds,
        };
        Commands = new PitCommandDispatcher(_sender, () => Engineer.State, () => _macros);
        PlanAuto = new PlanAutoApplier(Commands, () => Engineer.State)
        {
            AutoApplyEnabled = Config.PlanAutoApply,
            MarkTires = Config.PlanAutoApplyTires,
        };
        Router = new CommandRouter(Engineer, Commands);

        ApplyLlm();

        Synth = CreateSynth(outputNumber);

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
    public bool IsDemoMode => _isDemo;

    /// <summary>Assistente hibrido (deterministico primeiro, IA local como reserva). Null quando LlmEnabled=false.</summary>
    public AiAssistant? Ai { get; private set; }
    public string AiStatusShort { get; private set; } = "IA local: desligada";
    public string AiStatusText { get; private set; } = "";

    /// <summary>Disparado quando a Configuracao e aplicada em runtime (a janela principal atualiza os textos).</summary>
    public event Action? ConfigChanged;
    public ISpeechSynthesizer Synth { get; private set; }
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

    /// <summary>
    /// Cria o sintetizador de acordo com a configuracao: Windows (SAPI) ou Piper (voz neural local).
    /// Se o Piper estiver escolhido mas a voz nao estiver baixada, cai na voz do Windows.
    /// </summary>
    private ISpeechSynthesizer CreateSynth(int outputNumber)
    {
        ISpeechSynthesizer synth;
        if (string.Equals(Config.TtsEngine, "piper", StringComparison.OrdinalIgnoreCase))
        {
            var piper = new PiperSynthesizer(Config.PiperVoice, Config.SpeechVolume, Config.SpeechRate);
            if (piper.IsAvailable)
            {
                synth = piper;
            }
            else
            {
                _logger.Warning("Voz Piper indisponível: {Status} — usando a voz do Windows.", piper.StatusMessage);
                piper.Dispose();
                synth = new WindowsSynthesizer(Config.VoiceName, Config.SpeechVolume, Config.SpeechRate);
            }
        }
        else
        {
            synth = new WindowsSynthesizer(Config.VoiceName, Config.SpeechVolume, Config.SpeechRate);
        }

        synth.RadioEffectEnabled = Config.RadioEffect;
        synth.BeepsEnabled = Config.RadioBeeps;
        synth.OutputDeviceNumber = outputNumber;
        return synth;
    }

    /// <summary>
    /// Aplica uma configuracao vinda da tela de Configuracao: salva o json e reaplica o que da
    /// para mudar em runtime (voz, radio, margem, historico, modelo Whisper, IA). Dispositivos vem por SetDevices.
    /// </summary>
    public void ApplyConfig(AppConfig updated)
    {
        var engineChanged = !string.Equals(Config.TtsEngine ?? "", updated.TtsEngine ?? "", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(Config.PiperVoice ?? "", updated.PiperVoice ?? "", StringComparison.OrdinalIgnoreCase);
        Config.TtsEngine = string.Equals(updated.TtsEngine, "piper", StringComparison.OrdinalIgnoreCase) ? "piper" : "sapi";
        Config.PiperVoice = PiperVoices.Find(updated.PiperVoice).Id;
        Config.OverlayPosition = OverlayLayout.Normalize(updated.OverlayPosition);
        Config.OverlayScreen = Math.Max(0, updated.OverlayScreen);
        Config.OverlayX = updated.OverlayX;
        Config.OverlayY = updated.OverlayY;
        Config.OverlayFields = OverlayFieldSet.Normalize(updated.OverlayFields);
        Config.MarginLaps = Math.Max(0, Math.Round(updated.MarginLaps, 2));
        Config.PitLossSeconds = Math.Clamp(Math.Round(updated.PitLossSeconds / 5) * 5, 0, 120);
        Config.PlanOfferEnabled = updated.PlanOfferEnabled;
        Config.PlanAutoApply = updated.PlanAutoApply;
        Config.PlanAutoApplyTires = updated.PlanAutoApplyTires;
        Config.SpotterEnabled = updated.SpotterEnabled;
        Config.CriticalAlertsInSilence = updated.CriticalAlertsInSilence;
        Config.CoachAutoEnabled = updated.CoachAutoEnabled;
        Config.SpeechVolume = Math.Clamp(updated.SpeechVolume, 0, 100);
        Config.SpeechRate = Math.Clamp(updated.SpeechRate, -10, 10);
        var voiceChanged = !string.Equals(Config.VoiceName ?? "", updated.VoiceName ?? "", StringComparison.OrdinalIgnoreCase);
        Config.VoiceName = updated.VoiceName ?? "";
        Config.RadioEffect = updated.RadioEffect;
        Config.RadioBeeps = updated.RadioBeeps;
        Config.ListenSeconds = Math.Clamp(updated.ListenSeconds, 3, 60);
        Config.HistoryEnabled = updated.HistoryEnabled;
        Config.WhisperModel = updated.WhisperModel ?? "";
        Config.LlmEnabled = updated.LlmEnabled;
        Config.LlmProvider = string.Equals(updated.LlmProvider, "ollama", StringComparison.OrdinalIgnoreCase) ? "ollama" : "openai";
        Config.LlmEndpoint = (updated.LlmEndpoint ?? "").Trim();
        Config.LlmModel = (updated.LlmModel ?? "").Trim();
        Config.LlmApiKey = (updated.LlmApiKey ?? "").Trim();
        Config.LlmTimeoutMs = Math.Clamp(updated.LlmTimeoutMs, 500, 60000);
        Config.Save();

        if (engineChanged || (Config.TtsEngine == "piper" && Synth is not PiperSynthesizer))
        {
            var previous = Synth;
            Synth = CreateSynth(previous.OutputDeviceNumber);
            previous.Dispose();
            _logger.Information("Voz trocada: motor={Engine} | {SynthStatus} | {SynthVoice}", Config.TtsEngine, Synth.StatusMessage, Synth.ActiveVoiceName);
        }

        Synth.Volume = Config.SpeechVolume;
        Synth.Rate = Config.SpeechRate;
        Synth.RadioEffectEnabled = Config.RadioEffect;
        Synth.BeepsEnabled = Config.RadioBeeps;
        if (voiceChanged && Config.VoiceName.Length > 0 && Synth is WindowsSynthesizer)
        {
            Synth.TrySelectVoice(Config.VoiceName);
        }

        Engineer.MarginLaps = Config.MarginLaps;
        Engineer.PitLossSeconds = Config.PitLossSeconds;
        PlanAuto.AutoApplyEnabled = Config.PlanAutoApply;
        PlanAuto.MarkTires = Config.PlanAutoApplyTires;
        EnsureHistory();
        SwitchWhisperModelIfNeeded();
        ApplyLlm();
        _logger.Information("Configuração aplicada: margem={Margin} parada={PitLoss}s oferta={Offer} volume={Volume} radio={Radio} bips={Beeps} escuta={Listen}s historico={History} IA={Llm}",
            Config.MarginLaps, Config.PitLossSeconds, Config.PlanOfferEnabled, Config.SpeechVolume, Config.RadioEffect, Config.RadioBeeps, Config.ListenSeconds, Config.HistoryEnabled, Config.LlmEnabled);
        ConfigChanged?.Invoke();
    }

    /// <summary>Troca microfone e saida pelo nome (tela de Configuracao). Nomes desconhecidos sao ignorados.</summary>
    public void SetDevices(string? inputName, string? outputName)
    {
        if (!string.IsNullOrWhiteSpace(inputName))
        {
            var idx = IndexOfDevice(InputDevices, inputName);
            var device = InputDevices[idx];
            if (!string.Equals(device.Name, InputDeviceName, StringComparison.OrdinalIgnoreCase))
            {
                InputDeviceName = device.Name;
                Config.InputDevice = device.Number == AudioDevices.SystemDefault ? "" : device.Name;
                if (Recognizer is WhisperRecognizer whisper)
                {
                    if (whisper.IsListening) whisper.Stop();
                    whisper.SetInputDevice(device.Number);
                }

                _logger.Information("Microfone selecionado: {Name} (numero {Number})", device.Name, device.Number);
            }
        }

        if (!string.IsNullOrWhiteSpace(outputName))
        {
            var idx = IndexOfDevice(OutputDevices, outputName);
            var device = OutputDevices[idx];
            if (!string.Equals(device.Name, OutputDeviceName, StringComparison.OrdinalIgnoreCase))
            {
                OutputDeviceName = device.Name;
                Config.OutputDevice = device.Number == AudioDevices.SystemDefault ? "" : device.Name;
                Synth.OutputDeviceNumber = device.Number;
                _logger.Information("Saída de voz selecionada: {Name} (numero {Number})", device.Name, device.Number);
            }
        }

        Config.Save();
    }

    private void EnsureHistory()
    {
        if (!Config.HistoryEnabled || _history is not null) return;
        try
        {
            _history = new LapHistoryStore();
            CoachPreferences = new CoachPreferencesStore(_history);
            _logger.Information("Histórico: {Path}", _history.DatabasePath);
        }
        catch (Exception ex)
        {
            _logger.Warning(ex, "Histórico indisponível; seguindo sem gravar voltas");
        }
    }

    private void SwitchWhisperModelIfNeeded()
    {
        if (Recognizer is not WhisperRecognizer whisper) return;
        var file = string.IsNullOrWhiteSpace(Config.WhisperModel) ? WhisperRecognizer.DefaultModelFileName : Config.WhisperModel;
        var path = Path.Combine(WhisperRecognizer.DefaultModelsDirectory, file);
        if (!whisper.SwitchModel(path, out var error))
        {
            _logger.Warning("Não troquei o modelo Whisper: {Error}", error);
        }
    }

    /// <summary>(Re)constroi o assistente de IA a partir da configuracao. Sem IA ligada, Ai fica null.</summary>
    public void ApplyLlm()
    {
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
                ApiKey = Config.LlmApiKey ?? "",
                TimeoutMs = Math.Clamp(Config.LlmTimeoutMs, 500, 60000),
            };
            ILlmClient client = provider == LlmProvider.Ollama
                ? new OllamaLlmClient(_llmOptions)
                : new OpenAiCompatibleLlmClient(_llmOptions);
            Ai = new AiAssistant(Router, client, message => _logger.Information("IA: {Message}", message), _llmOptions.MaxActions);
            var label = _llmOptions.Model.Length > 0 ? _llmOptions.Model : "modelo do servidor";
            AiStatusShort = $"IA: {label} ({_llmOptions.Endpoint})";
            AiStatusText = $"IA ativa · provedor {_llmOptions.Provider} · {_llmOptions.Endpoint} · modelo {label} · timeout {_llmOptions.TimeoutMs} ms";
        }
        else
        {
            _llmOptions = null;
            Ai = null;
            AiStatusShort = "IA local: desligada";
            AiStatusText = "IA desligada. Ative em Configuração.";
        }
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
        public bool SendTelemCommand(int mode) => Inner?.SendTelemCommand(mode) ?? false;
        public bool SendReloadTextures(int mode, int carIndex = 0) => Inner?.SendReloadTextures(mode, carIndex) ?? false;
    }
}
