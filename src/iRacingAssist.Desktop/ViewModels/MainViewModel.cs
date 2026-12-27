using System.Windows;
using System.Windows.Threading;
using System.IO;
using iRacingAssist.AI;
using iRacingAssist.Core.Alerts;
using iRacingAssist.Core.Analysis;
using iRacingAssist.Core.Coaching;
using iRacingAssist.Core.Commands;
using iRacingAssist.Core.Config;
using iRacingAssist.Core.Engineer;
using iRacingAssist.Core.Formatting;
using iRacingAssist.Core.Strategy;
using iRacingAssist.Core.Telemetry;
using iRacingAssist.Desktop.Services;
using iRacingAssist.Voice;

namespace iRacingAssist.Desktop.ViewModels;

/// <summary>
/// Estado da tela. Toda decisao (calculo de combustivel, intencao, resposta)
/// vive em iRacingAssist.Core; aqui so ha formatacao para exibicao.
/// </summary>
public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly AppHost _host;
    private bool _listeningByPtt;
    private bool _checkeredSeen;
    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _listenTimer;
    private readonly DispatcherTimer _speechTimer;
    private readonly PlanOfferCoordinator _planOffer = new();
    private readonly StraightDetector _straight = new();
    private readonly CalmSpeechGate _answerGate = new();
    private readonly PracticeCoach _practiceCoach = new();
    private SpeechMode _voiceMode = SpeechMode.Normal;
    private string _voiceModeText = "";
    public string VoiceModeText { get => _voiceModeText; private set => Set(ref _voiceModeText, value); }
    private Visibility _voiceModeVisibility = Visibility.Collapsed;
    public Visibility VoiceModeVisibility { get => _voiceModeVisibility; private set => Set(ref _voiceModeVisibility, value); }
    private bool _awaitingPlanAnswer;
    private DateTime _planAnswerDeadline;
    private DispatcherTimer? _offerSpeakTimer;
    private readonly DispatcherTimer _alertHideTimer;
    private RaceEngineerState _state = new();
    private OverlayWindow? _overlay;

    public MainViewModel(AppHost host)
    {
        _host = host;
        _dispatcher = Application.Current.Dispatcher;

        _host.SnapshotArrived += OnSnapshotArrived;
        _host.Commands.Changed += OnCommandFeedback;
        _host.Recognizer.Recognized += OnRecognized;
        _host.Recognizer.Failed += OnRecognizerFailed;

        _listenTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Math.Max(1, host.Config.ListenSeconds)) };
        _listenTimer.Tick += (_, _) => StopListening("Tempo de escuta encerrado.");

        // fila de alertas do engenheiro (docs/011): verifica 4x por segundo se ja pode falar
        _speechTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _speechTimer.Tick += (_, _) => PumpSpeech();
        _speechTimer.Start();

        _alertHideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(14) };
        _alertHideTimer.Tick += (_, _) =>
        {
            _alertHideTimer.Stop();
            AlertVisibility = Visibility.Collapsed;
        };

        AskCommand = new RelayCommand(_ => Ask(QuestionText));
        ListenCommand = new RelayCommand(_ => ToggleListening());
        TestVoiceCommand = new RelayCommand(_ => TestVoice());
        DemoCommand = new RelayCommand(_ => _host.ToggleDemo());
        PrevInputCommand = new RelayCommand(_ => CycleInput(-1));
        NextInputCommand = new RelayCommand(_ => CycleInput(1));
        PrevOutputCommand = new RelayCommand(_ => CycleOutput(-1));
        NextOutputCommand = new RelayCommand(_ => CycleOutput(1));
        PttCommand = new RelayCommand(_ => TogglePttCapture());
        ClearPttCommand = new RelayCommand(_ => ClearPtt());
        ToggleCompactCommand = new RelayCommand(_ => ToggleCompact());
        DiagnosticoCommand = new RelayCommand(_ => RunDiagnostic());

        AiStatusText = _host.AiStatusShort;
        InputDeviceText = _host.InputDeviceName;
        OutputDeviceText = _host.OutputDeviceName;

        PropertyChanged += (_, e) =>
        {
            if (_overlay is not { IsVisible: true }) return;
            if (e.PropertyName is nameof(PlanText) or nameof(LastAnswerText) or nameof(FieldText) or nameof(PositionText) or nameof(SessionText)
                or nameof(FuelText) or nameof(AutonomyText) or nameof(LapsRemainingText) or nameof(LapTimesText) or nameof(RelativeText) or nameof(IncidentText))
            {
                UpdateOverlay();
            }
        };

        if (_host.Config.OverlayVisible) SetOverlay(true, persist: false);
        PttText = _host.Ptt.Binding.Display;

        _host.Ptt.Pressed += OnPttPressed;
        _host.Ptt.Released += OnPttReleased;
        _host.ConfigChanged += OnHostConfigChanged;
        _host.PlanAuto.Announced += OnPlanAutoAnnounced;
        _host.Ptt.CaptureCompleted += OnPttCaptured;
        _host.Ptt.CaptureCancelled += OnPttCaptureCancelled;

        ApplySnapshot(_state.Telemetry);
        RefreshVoiceStatus();
    }

    public RelayCommand AskCommand { get; }
    public RelayCommand ListenCommand { get; }
    public RelayCommand TestVoiceCommand { get; }
    public RelayCommand DemoCommand { get; }
    public RelayCommand PrevInputCommand { get; }
    public RelayCommand NextInputCommand { get; }
    public RelayCommand PrevOutputCommand { get; }
    public RelayCommand NextOutputCommand { get; }
    public RelayCommand PttCommand { get; }
    public RelayCommand ClearPttCommand { get; }
    public RelayCommand ToggleCompactCommand { get; }
    public RelayCommand DiagnosticoCommand { get; }

    // --- Cabecalho / conexao ---
    private string _connectionKey = "off";
    public string ConnectionKey { get => _connectionKey; private set => Set(ref _connectionKey, value); }
    private string _connectionText = "AGUARDANDO O IRACING";
    public string ConnectionText { get => _connectionText; private set => Set(ref _connectionText, value); }
    private Visibility _demoBannerVisibility = Visibility.Collapsed;
    public Visibility DemoBannerVisibility { get => _demoBannerVisibility; private set => Set(ref _demoBannerVisibility, value); }
    private string _demoButtonText = "Ativar demonstração";
    public string DemoButtonText { get => _demoButtonText; private set => Set(ref _demoButtonText, value); }

    // --- Combustivel ---
    private string _fuelText = "—";
    public string FuelText { get => _fuelText; private set => Set(ref _fuelText, value); }
    private string _autonomyText = "Sem dados";
    public string AutonomyText { get => _autonomyText; private set => Set(ref _autonomyText, value); }
    private double _fuelPctValue;
    public double FuelPctValue { get => _fuelPctValue; private set => Set(ref _fuelPctValue, value); }
    private string _consumptionText = "Consumo: aguardando uma volta completa.";
    public string ConsumptionText { get => _consumptionText; private set => Set(ref _consumptionText, value); }

    // --- Estrategia ---
    private string _verdictKey = "idle";
    public string VerdictKey { get => _verdictKey; private set => Set(ref _verdictKey, value); }
    private string _verdictText = "Aguardando dados do simulador";
    public string VerdictText { get => _verdictText; private set => Set(ref _verdictText, value); }
    private string _verdictDetail = "";
    public string VerdictDetail { get => _verdictDetail; private set => Set(ref _verdictDetail, value); }
    private string _lapsRemainingText = "—";
    public string LapsRemainingText { get => _lapsRemainingText; private set => Set(ref _lapsRemainingText, value); }
    private string _neededText = "—";
    public string NeededText { get => _neededText; private set => Set(ref _neededText, value); }
    private string _marginText = "—";
    public string MarginText { get => _marginText; private set => Set(ref _marginText, value); }
    private string _maxUseText = "—";
    public string MaxUseText { get => _maxUseText; private set => Set(ref _maxUseText, value); }
    private string _samplesText = "0";
    public string SamplesText { get => _samplesText; private set => Set(ref _samplesText, value); }

    // --- Box (comandos de pit) ---
    private string _boxSummaryText = "Nada marcado";
    public string BoxSummaryText { get => _boxSummaryText; private set => Set(ref _boxSummaryText, value); }
    private string _boxStateKey = "idle";
    public string BoxStateKey { get => _boxStateKey; private set => Set(ref _boxStateKey, value); }
    private string _boxStateText = "Nenhum comando enviado nesta sessão.";
    public string BoxStateText { get => _boxStateText; private set => Set(ref _boxStateText, value); }

    // --- Sessao ---
    private string _trackName = "—";
    public string TrackName { get => _trackName; private set => Set(ref _trackName, value); }
    private string _carName = "—";
    public string CarName { get => _carName; private set => Set(ref _carName, value); }
    private string _sessionText = "Sem sessão ativa";
    public string SessionText { get => _sessionText; private set => Set(ref _sessionText, value); }
    private string _positionText = "—";
    public string PositionText { get => _positionText; private set => Set(ref _positionText, value); }
    private string _speedText = "—";
    public string SpeedText { get => _speedText; private set => Set(ref _speedText, value); }
    private string _flagText = "—";
    public string FlagText { get => _flagText; private set => Set(ref _flagText, value); }
    private string _lapTimesText = "—";
    public string LapTimesText { get => _lapTimesText; private set => Set(ref _lapTimesText, value); }

    // --- Voz ---
    private string _voiceStatusText = "Microfone";
    public string VoiceStatusText { get => _voiceStatusText; private set => Set(ref _voiceStatusText, value); }
    private string _inputDeviceText = "Padrão do Windows";
    public string InputDeviceText { get => _inputDeviceText; private set => Set(ref _inputDeviceText, value); }
    private string _outputDeviceText = "Padrão do Windows";
    public string OutputDeviceText { get => _outputDeviceText; private set => Set(ref _outputDeviceText, value); }
    private bool _compact;
    public double WindowWidth { get => _windowWidth; private set => Set(ref _windowWidth, value); }
    private double _windowWidth = 1240;
    public double WindowHeight { get => _windowHeight; private set => Set(ref _windowHeight, value); }
    private double _windowHeight = 1010;
    public double WindowMinWidth { get => _windowMinWidth; private set => Set(ref _windowMinWidth, value); }
    private double _windowMinWidth = 1100;
    public double WindowMinHeight { get => _windowMinHeight; private set => Set(ref _windowMinHeight, value); }
    private double _windowMinHeight = 870;
    public bool WindowTopmost { get => _windowTopmost; private set => Set(ref _windowTopmost, value); }
    private bool _windowTopmost;
    public ResizeMode WindowResizeMode { get => _windowResizeMode; private set => Set(ref _windowResizeMode, value); }
    private ResizeMode _windowResizeMode = ResizeMode.CanResize;
    public Visibility MainVisibility { get => _mainVisibility; private set => Set(ref _mainVisibility, value); }
    private Visibility _mainVisibility = Visibility.Visible;
    public Visibility CompactVisibility { get => _compactVisibility; private set => Set(ref _compactVisibility, value); }
    private Visibility _compactVisibility = Visibility.Collapsed;
    public string CompactLine1 { get => _compactLine1; private set => Set(ref _compactLine1, value); }
    private string _compactLine1 = "—";
    public string CompactLine2 { get => _compactLine2; private set => Set(ref _compactLine2, value); }
    private string _compactLine2 = "—";
    public double[]? ChartBest { get => _chartBest; private set => Set(ref _chartBest, value); }
    private double[]? _chartBest;
    public double[]? ChartLast { get => _chartLast; private set => Set(ref _chartLast, value); }
    private double[]? _chartLast;
    public string ChartInfo { get => _chartInfo; private set => Set(ref _chartInfo, value); }
    private string _chartInfo = "";
    public string ChartBestLabel { get => _chartBestLabel; private set => Set(ref _chartBestLabel, value); }
    private string _chartBestLabel = "Melhor volta";
    public string ChartLastLabel { get => _chartLastLabel; private set => Set(ref _chartLastLabel, value); }
    private string _chartLastLabel = "Última volta";
    public Visibility ChartVisibility { get => _chartVisibility; private set => Set(ref _chartVisibility, value); }
    private Visibility _chartVisibility = Visibility.Collapsed;
    private int _chartLapCount = -1;

    private string _aiStatusText = "IA local: desligada";
    public string AiStatusText { get => _aiStatusText; private set => Set(ref _aiStatusText, value); }
    private string _pttText = "não definido";
    public string PttText { get => _pttText; private set => Set(ref _pttText, value); }
    private string _pttButtonText = "Definir";
    public string PttButtonText { get => _pttButtonText; private set => Set(ref _pttButtonText, value); }
    private string _voiceDetailText = "";
    public string VoiceDetailText { get => _voiceDetailText; private set => Set(ref _voiceDetailText, value); }
    private Visibility _listeningVisibility = Visibility.Collapsed;
    public Visibility ListeningVisibility { get => _listeningVisibility; private set => Set(ref _listeningVisibility, value); }
    private string _lastCommandText = "—";
    public string LastCommandText { get => _lastCommandText; private set => Set(ref _lastCommandText, value); }
    private string _lastAnswerText = "Pergunte algo como: quanto combustível tenho?";
    public string LastAnswerText { get => _lastAnswerText; private set => Set(ref _lastAnswerText, value); }
    private string _lastAlertText = "";
    public string LastAlertText { get => _lastAlertText; private set => Set(ref _lastAlertText, value); }
    private Visibility _alertVisibility = Visibility.Collapsed;
    public Visibility AlertVisibility { get => _alertVisibility; private set => Set(ref _alertVisibility, value); }
    private string _questionText = "";
    public string QuestionText { get => _questionText; set => Set(ref _questionText, value); }

    private string _planText = "";
    public string PlanText { get => _planText; private set => Set(ref _planText, value); }

    private string _fieldText = "";
    private string _relativeText = "";
    private string _incidentText = "";
    public string FieldText { get => _fieldText; private set => Set(ref _fieldText, value); }
    public string RelativeText { get => _relativeText; private set => Set(ref _relativeText, value); }
    public string IncidentText { get => _incidentText; private set => Set(ref _incidentText, value); }

    // ---------------------------------------------------------------------

    private void OnSnapshotArrived(TelemetrySnapshot snapshot)
    {
        _dispatcher.BeginInvoke(() => ApplySnapshot(snapshot));
    }

    private void ApplySnapshot(TelemetrySnapshot s)
    {
        var laps = _host.Recorder.Laps;
        _state = _host.Engineer.Process(s, laps, _host.HistorySummary);
        var fuel = _state.Fuel;
        UpdateCompactLines(fuel, s);
        if (laps.Count != _chartLapCount)
        {
            _chartLapCount = laps.Count;
            UpdateChart(laps);
        }

        ConnectionKey = s.Mode switch
        {
            SourceMode.Demo => "demo",
            SourceMode.IRacing => "live",
            SourceMode.Ibt => "demo",
            _ => "off",
        };
        ConnectionText = s.Mode switch
        {
            SourceMode.Demo => "MODO DEMONSTRAÇÃO",
            SourceMode.IRacing => "CONECTADO AO IRACING",
            SourceMode.Ibt => "ARQUIVO .IBT",
            _ => "AGUARDANDO O IRACING",
        };
        DemoBannerVisibility = s.Mode == SourceMode.Demo ? Visibility.Visible : Visibility.Collapsed;
        DemoButtonText = s.Mode == SourceMode.Demo ? "Sair da demonstração" : "Ativar demonstração";

        // Combustivel
        FuelText = fuel.FuelLiters is { } liters ? RaceFormat.Number(liters, "0.0") : "—";
        var fuelPct = s.FuelPct;
        if (fuelPct is null && fuel.FuelLiters is { } fuelNow && fuelNow > 0) fuelPct = fuelNow / 46.0;
        FuelPctValue = Math.Clamp((fuelPct ?? 0) * 100, 0, 100);
        AutonomyText = fuel.AutonomyLaps is { } autonomy
            ? $"+{autonomy.ToString("0", RaceFormat.PtBr)} voltas pelo consumo médio"
            : (s.Mode == SourceMode.Disconnected ? "Sem dados" : "Aguardando consumo medido");
        ConsumptionText = fuel.MedianPerLap is { } median
            ? $"Consumo médio {RaceFormat.Liters(median)} por volta · {fuel.Samples} volta{(fuel.Samples == 1 ? "" : "s")} medida{(fuel.Samples == 1 ? "" : "s")}"
            : s.Mode == SourceMode.Disconnected
                ? "Consumo: sem dados do simulador."
                : fuel.Basis == FuelBasis.InstantRate && fuel.EffectivePerLap is { } instantLap
                    ? $"Estimativa de {RaceFormat.Liters(instantLap, "0.00")} por volta pelo consumo instantâneo · aguardando a 1ª volta"
                    : fuel.Basis == FuelBasis.Memory && fuel.EffectivePerLap is { } memoryLap
                        ? $"Consumo guardado de {RaceFormat.Liters(memoryLap, "0.00")} por volta (sessões anteriores) · {fuel.MemorySamples} voltas na memória"
                        : "Consumo: aguardando uma volta completa.";

        // Estrategia
        LapsRemainingText = fuel.LapsRemaining is { } remaining ? $"{remaining}" : "—";
        NeededText = fuel.FuelNeededLiters is { } needed ? $"{RaceFormat.Number(needed)} L" : "—";
        MarginText = $"{RaceFormat.Number(fuel.MarginLaps ?? _host.Config.MarginLaps, "0.0")} volta";
        MaxUseText = fuel.MaxPerLap is { } max ? $"{RaceFormat.Number(max)} L/volta" : "—";
        SamplesText = fuel.Samples.ToString();

        (VerdictKey, VerdictText, VerdictDetail) = DescribeVerdict(fuel, s.Mode);
        PlanText = _state.Plan.ShortLine;

        _host.Commands.OnSnapshot(s);
        _host.PlanAuto.OnSnapshot(s);
        UpdateBoxState(s);

        PublishReportOnCheckered(s);
        MaybeOfferPlan(s);

        foreach (var alert in _host.Alerts.Evaluate(_state, DateTimeOffset.Now))
        {
            _host.Logger.Information("Alerta [{Severity}] {Key}: {Text}", alert.Severity, alert.Key, alert.Text);
            _host.Scheduler.Enqueue(alert.Text, alert.Severity, DateTimeOffset.Now);
            ShowAlert(alert.Text);
        }

        // coach automatico no treino/teste: erros repetidos nas duas ultimas voltas (respeita curvas silenciadas)
        if (_host.Config.CoachAutoEnabled)
        {
            var mutedCorners = _host.CoachPreferences.MutedCorners(s.TrackName);
            foreach (var alert in _practiceCoach.Evaluate(_state, DateTimeOffset.Now, mutedCorners))
            {
                _host.Logger.Information("Alerta [{Severity}] {Key}: {Text}", alert.Severity, alert.Key, alert.Text);
                _host.Scheduler.Enqueue(alert.Text, alert.Severity, DateTimeOffset.Now);
                ShowAlert(alert.Text);
            }
        }

        // Sessao
        TrackName = string.IsNullOrWhiteSpace(s.TrackName) ? "—" : s.TrackName;
        CarName = string.IsNullOrWhiteSpace(s.CarName) ? (s.Mode == SourceMode.Disconnected ? "—" : "Carro não identificado") : s.CarName;

        if (s.Mode == SourceMode.Disconnected)
        {
            SessionText = "Sem sessão ativa";
        }
        else if (s.Lap is { } lap)
        {
            var kind = RaceFormat.SessionKindText(s.SessionKind);
            SessionText = s.SessionLapsTotal is { } total
                ? $"{kind} · Volta {lap} de {total}"
                : $"{kind} · Volta {lap}";
        }
        else
        {
            SessionText = RaceFormat.SessionKindText(s.SessionKind);
        }

        PositionText = s.Position is { } pos
            ? (s.TotalCars is { } carCount ? $"{pos}º de {carCount}" : $"{pos}º")
            : "—";
        SpeedText = s.SpeedKmh is { } speed ? RaceFormat.Kmh(speed) : "—";
        FlagText = s.Mode == SourceMode.Disconnected ? "—" : FlagNames.Describe(s.Flags);
        LapTimesText = s.Mode == SourceMode.Disconnected
            ? "—"
            : $"Melhor {RaceFormat.LapTime(s.LapBestSec)} · Última {RaceFormat.LapTime(s.LapLastSec)}";

        var (relativesText, incidentsText) = BuildFieldParts(_state, s);
        RelativeText = relativesText;
        IncidentText = incidentsText;
        FieldText = string.Join(" · ", new[] { relativesText, incidentsText }.Where(x => x.Length > 0));
    }

    private static (string Relatives, string Incidents) BuildFieldParts(RaceEngineerState state, TelemetrySnapshot s)
    {
        var relatives = new List<string>();
        var f = state.Field;
        if (f.Available)
        {
            if (f.CarAhead is { } ahead)
            {
                var gap = ahead.GapSeconds is { } g ? $"{RaceFormat.Number(g, "0.0")} s" : "gap —";
                relatives.Add($"Frente: {gap} ({(int)Math.Round(ahead.DistanceMeters)} m)");
            }

            if (f.CarBehind is { } behind)
            {
                var gap = behind.GapSeconds is { } g ? $"{RaceFormat.Number(g, "0.0")} s" : "gap —";
                relatives.Add($"Atrás: {gap} ({(int)Math.Round(behind.DistanceMeters)} m)");
            }
        }

        var incidents = "";
        if (s.IncidentCount is { } count)
        {
            incidents = s.IncidentLimit is { } limit ? $"Incidentes: {count}/{limit}" : $"Incidentes: {count}";
        }

        return (string.Join(" · ", relatives), incidents);
    }

    private static (string Key, string Text, string Detail) DescribeVerdict(FuelPlan fuel, SourceMode mode)
    {
        if (fuel.FuelLiters is null)
        {
            return mode == SourceMode.Disconnected
                ? ("off", "Aguardando o iRacing", "Abra o simulador ou ative a demonstração.")
                : ("off", "Sem leitura de combustível", "Este carro/sessão não expõe FuelLevel.");
        }

        if (fuel.Basis == FuelBasis.None)
        {
            return ("idle", "Aguardando dados de consumo", "O consumo por volta aparece ao cruzar a linha, ou pela memória deste carro nesta pista.");
        }

        var basisNote = fuel.Basis switch
        {
            FuelBasis.Memory => "Base: consumo guardado deste carro nesta pista. ",
            FuelBasis.InstantRate => "Base: consumo instantâneo, confirme após a primeira volta. ",
            _ => "",
        };

        switch (fuel.Verdict)
        {
            case FuelVerdict.Enough:
            {
                var spare = (fuel.FuelLiters ?? 0) - (fuel.FuelNeededLiters ?? 0);
                return ("ok", "Combustível suficiente para terminar", $"{basisNote}Sobra cerca de {RaceFormat.Liters(spare)} além da margem.");
            }
            case FuelVerdict.Marginal:
                return ("warn", "No limite: dá para terminar, sem margem", $"{basisNote}Recomendo planejar um pit stop.");
            case FuelVerdict.NotEnough:
                return ("bad", $"Vai faltar {RaceFormat.Liters(fuel.FuelShortfallLiters ?? 0)}",
                    $"{basisNote}Planeje abastecimento no próximo pit stop.");
            default:
            {
                if (fuel.LapsRemaining is null)
                {
                    return ("idle", $"Autonomia de {fuel.AutonomyLaps?.ToString("0", RaceFormat.PtBr) ?? "—"} voltas",
                        "Fora de corrida ou sessão sem voltas definidas: não há alvo para comparar.");
                }

                return ("idle", "Sem dados suficientes para a estratégia", "Faltam voltas ou informações da sessão.");
            }
        }
    }

    // --- Box ---

    private void UpdateBoxState(TelemetrySnapshot s)
    {
        BoxSummaryText = s.Mode == SourceMode.Disconnected ? "—" : PitServiceFlags.Describe(s.PitSvcFlags, s.PitSvcFuelLiters);

        if (s.Mode == SourceMode.IRacing && _host.IsElevationBlocked())
        {
            BoxStateKey = "bad";
            BoxStateText = "O iRacing está como administrador: abra este app como administrador, senão o Windows bloqueia os comandos.";
            return;
        }

        var last = _host.Commands.Last;
        (BoxStateKey, BoxStateText) = last.State switch
        {
            CommandState.Confirmed => ("ok", "Confirmado pelo simulador."),
            CommandState.Sent when last.Detail.Contains("sem confirmação", StringComparison.Ordinal) => ("idle", "Enviado — sem confirmação pela telemetria."),
            CommandState.Sent => ("warn", "Enviado — aguardando confirmação do simulador…"),
            CommandState.NotConfirmed => ("bad", "Sem confirmação do simulador — confira o painel de pit do iRacing."),
            CommandState.Rejected => ("bad", "Último comando recusado: " + Shorten(last.Message)),
            _ => ("idle", "Nenhum comando enviado nesta sessão."),
        };
    }

    private static string Shorten(string text) => text.Length <= 70 ? text : text[..67] + "…";

    private void OnCommandFeedback(CommandFeedback feedback)
    {
        _dispatcher.BeginInvoke(() =>
        {
            if (feedback.State is CommandState.Confirmed or CommandState.NotConfirmed)
            {
                LastAnswerText = feedback.Message;
                _host.Synth.Speak(feedback.Message);
            }

            UpdateBoxState(_state.Telemetry);
        });
    }

    // --- Voz ---

    public void RefreshVoiceStatus()
    {
        if (_host.Recognizer.IsAvailable)
        {
            VoiceStatusText = _host.RecognizerEngine == "whisper"
                ? "Microfone pronto (Whisper local, pt-BR)"
                : "Microfone pronto (Windows, pt-BR)";
            var shortcut = _host.Ptt.Binding.Kind == PttKind.None ? "botão Ouvir" : $"PTT: {_host.Ptt.Binding.Display}";
            VoiceDetailText = _host.InputDeviceSelectable
                ? $"Ouvindo {_host.InputDeviceName}. {shortcut}."
                : $"O reconhecedor do Windows usa sempre o microfone padrão. {shortcut}.";
        }
        else
        {
            VoiceStatusText = "Microfone indisponível";
            VoiceDetailText = "Sem reconhecedor de voz disponível. Use o campo de texto abaixo.";
        }

        if (!_host.Synth.IsAvailable)
        {
            VoiceDetailText += " " + _host.Synth.StatusMessage;
        }
    }

    private void CycleInput(int direction)
    {
        _host.CycleInputDevice(direction);
        AiStatusText = _host.AiStatusShort;
        InputDeviceText = _host.InputDeviceName;
        RefreshVoiceStatus();
    }

    private void CycleOutput(int direction)
    {
        _host.CycleOutputDevice(direction);
        OutputDeviceText = _host.OutputDeviceName;
    }

    /// <summary>Botao Ouvir: alterna uma janela de escuta de ListenSeconds.</summary>
    public void ToggleListening()
    {
        if (_host.Recognizer.IsListening && !_listeningByPtt)
        {
            StopListening("Escuta encerrada.");
            return;
        }

        StartListening(TimeSpan.FromSeconds(Math.Max(1, _host.Config.ListenSeconds)), byPtt: false);
    }

    private void StartListening(TimeSpan window, bool byPtt)
    {
        if (!_host.Recognizer.IsListening)
        {
            _host.Recognizer.Start();
        }

        if (!_host.Recognizer.IsListening) return;

        _listeningByPtt = byPtt;
        _listenTimer.Stop();
        _listenTimer.Interval = window;
        _listenTimer.Start();
        ListeningVisibility = Visibility.Visible;
        VoiceDetailText = "Ouvindo… fale agora.";
    }

    /// <summary>Ao ver a bandeira quadriculada, gera o relatorio pos-sessao: arquivo markdown + resumo falado.</summary>
    private void PublishReportOnCheckered(TelemetrySnapshot s)
    {
        var checkered = (s.Flags & FlagNames.Checkered) != 0;
        if (!checkered)
        {
            _checkeredSeen = false;
            return;
        }

        if (_checkeredSeen) return;
        _checkeredSeen = true;

        try
        {
            var report = WriteReportFile(s);
            ShowAlert(report.VoiceSummary);
            _host.Scheduler.Enqueue(report.VoiceSummary, AlertSeverity.Important, DateTimeOffset.Now);
        }
        catch (Exception ex)
        {
            _host.Logger.Warning(ex, "Falha ao gerar o relatório pós-sessão");
        }
    }

    private SessionReport WriteReportFile(TelemetrySnapshot s)
    {
        var report = SessionReport.Build(s.TrackName, s.CarName, s.SessionKind, _host.Recorder.Laps);
        var directory = AppPaths.ReportsDirectory;
        Directory.CreateDirectory(directory);
        var file = Path.Combine(directory, $"relatorio-{DateTime.Now:yyyyMMdd-HHmmss}.md");
        File.WriteAllText(file, report.Markdown);
        _host.Logger.Information("Relatório pós-sessão: {File} | {Summary}", file, report.VoiceSummary);
        return report;
    }

    private void UpdateCompactLines(FuelPlan fuel, TelemetrySnapshot s)
    {
        var autonomy = fuel.AutonomyLaps is { } laps ? $"{laps:0} volta(s)" : "—";
        var remaining = fuel.LapsRemaining is { } rest ? rest.ToString() : "—";
        var position = s.Position is { } pos ? RaceFormat.Ordinal(pos) : "—";
        CompactLine1 = $"Autonomia {autonomy} · faltam {remaining} · {position}";
        CompactLine2 = $"Última {RaceFormat.LapTime(s.LapLastSec)} · melhor {RaceFormat.LapTime(s.LapBestSec)}";
    }

    /// <summary>Gráfico de velocidade: última volta fechada contra a melhor volta válida (101 pontos).</summary>
    private void UpdateChart(IReadOnlyList<LapRecord> laps)
    {
        var withProfile = laps.Where(l => l.Points.Length >= LapRecorder.ProfilePoints).OrderBy(l => l.LapNumber).ToList();
        var valid = withProfile.Where(l => l.Valid && l.LapTimeSec > 0).ToList();
        if (valid.Count == 0)
        {
            ChartVisibility = Visibility.Collapsed;
            return;
        }

        var best = valid.OrderBy(l => l.LapTimeSec).First();
        var last = withProfile[^1];
        if (last.LapNumber == best.LapNumber)
        {
            var other = valid.Where(l => l.LapNumber != best.LapNumber).OrderBy(l => l.LapNumber).LastOrDefault();
            if (other is null)
            {
                // so uma volta valida: mostra ela contra ela mesma
                other = best;
            }

            last = other;
        }

        ChartBest = best.Points.OrderBy(p => p.Pct).Select(p => p.SpeedKmh).ToArray();
        ChartLast = last.Points.OrderBy(p => p.Pct).Select(p => p.SpeedKmh).ToArray();
        ChartBestLabel = $"Melhor · volta {best.LapNumber} · {RaceFormat.LapTime(best.LapTimeSec)}";
        ChartLastLabel = $"Última · volta {last.LapNumber} · {RaceFormat.LapTime(last.LapTimeSec)}";
        var diff = last.LapTimeSec - best.LapTimeSec;
        ChartInfo = $"{diff:+0.00;-0.00;0.00} s".Replace(",", ".");
        ChartVisibility = Visibility.Visible;
    }

    private void ToggleCompact()
    {
        _compact = !_compact;
        if (_compact)
        {
            WindowMinWidth = 420;
            WindowMinHeight = 170;
            WindowWidth = 470;
            WindowHeight = 190;
            WindowTopmost = true;
            WindowResizeMode = ResizeMode.NoResize;
            MainVisibility = Visibility.Collapsed;
            CompactVisibility = Visibility.Visible;
        }
        else
        {
            WindowMinWidth = 1100;
            WindowMinHeight = 870;
            WindowWidth = 1240;
            WindowHeight = 1010;
            WindowTopmost = false;
            WindowResizeMode = ResizeMode.CanResize;
            MainVisibility = Visibility.Visible;
            CompactVisibility = Visibility.Collapsed;
        }
    }

    private void RunDiagnostic()
    {
        try
        {
            var text = DiagnosticReport.Build(_host, _host.Config);
            var file = DiagnosticReport.Save(text);
            _host.Logger.Information("Diagnóstico salvo em {File}", file);
            ShowAlert($"Diagnóstico salvo em {file}");
        }
        catch (Exception ex)
        {
            _host.Logger.Warning(ex, "Falha ao gerar o diagnóstico");
            ShowAlert($"Não consegui gerar o diagnóstico: {ex.Message}");
        }
    }

    private void ShowAlert(string text)
    {
        LastAlertText = text;
        AlertVisibility = Visibility.Visible;
        _alertHideTimer.Stop();
        _alertHideTimer.Start();
    }

    /// <summary>Fala o proximo alerta quando o piloto esta em momento tranquilo (ou o alerta e critico).</summary>
    private void PumpSpeech()
    {
        if (_state.Telemetry.Mode == SourceMode.Disconnected) return;

        var t = _state.Telemetry;
        var driverBusy = (t.Brake ?? 0) > 0.35
            || Math.Abs(t.LatAccel ?? 0) > 14.0
            || _host.Recognizer.IsListening
            || _host.Ptt.IsPressed
            || _host.Synth.IsSpeaking;

        var now = DateTimeOffset.Now;
        var isStraight = _straight.Update(t, now);

        // resposta adiada (silencio / so nas retas): fala quando o trecho ficar calmo ou vier a reta
        if (_answerGate.HasPending && !_host.Synth.IsSpeaking && !_host.Recognizer.IsListening && !_host.Ptt.IsPressed)
        {
            var ready = _answerGate.Ready(t, isStraight, now);
            if (ready is not null)
            {
                _host.Synth.Speak(ready);
                _host.Logger.Information("Resposta falada (trecho calmo/reta): {Text}", ready);
                return;
            }
        }

        var message = _host.Scheduler.TryDequeue(now, driverBusy, _host.Synth.IsSpeaking, _voiceMode, isStraight, _host.Config.CriticalAlertsInSilence);
        if (message is null) return;

        _host.Synth.Speak(message.Text);
        ShowAlert(message.Text);
        _host.Logger.Information("Alerta falado [{Severity}]: {Text}", message.Severity, message.Text);
    }

    private void StopListening(string message)
    {
        _listenTimer.Stop();
        _offerSpeakTimer?.Stop();
        _listeningByPtt = false;
        if (_host.Recognizer.IsListening) _host.Recognizer.Stop();
        ListeningVisibility = Visibility.Collapsed;
        if (_host.Recognizer.IsAvailable) VoiceDetailText = message;
    }

    /// <summary>
    /// Quando a corrida esta rodando e o plano existe, oferece uma vez por sessao:
    /// "Tenho um planejamento para esta corrida. Quer que eu fale?" -> se responder sim, fala o plano.
    /// </summary>
    private void MaybeOfferPlan(TelemetrySnapshot s)
    {
        if (!_host.Config.PlanOfferEnabled || _awaitingPlanAnswer) return;
        if (_host.Ptt.IsCapturing || _host.Recognizer.IsListening || _host.Synth.IsSpeaking) return;
        if (!_planOffer.ShouldOffer(s, _state.Plan)) return;

        _planOffer.MarkOffered();
        const string text = "Tenho um planejamento para esta corrida. Quer que eu fale?";
        _host.Logger.Information("Oferta do plano: {Text}", text);
        LastAnswerText = text;
        _awaitingPlanAnswer = true;
        _planAnswerDeadline = DateTime.Now.AddSeconds(120);
        _host.Synth.Speak(text);

        // espera a fala terminar para abrir uma janela curta de escuta (sim/não)
        var ticks = 0;
        _offerSpeakTimer?.Stop();
        _offerSpeakTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        _offerSpeakTimer.Tick += (_, _) =>
        {
            if (_host.Synth.IsSpeaking && ticks++ < 40) return;
            _offerSpeakTimer?.Stop();
            if (!_awaitingPlanAnswer) return;
            VoiceDetailText = "Responda sim ou não (ou faça outra pergunta)…";
            StartListening(TimeSpan.FromSeconds(7), byPtt: false);
        };
        _offerSpeakTimer.Start();
    }

    // --- Push-to-talk configurable (segurar = falar, soltar = parar) ---

    private DateTime _pttPressedAt;
    private bool _pttStartedListening;

    private void OnPttPressed()
    {
        _dispatcher.BeginInvoke(() =>
        {
            if (_host.Ptt.IsCapturing) return;
            if (!_host.Recognizer.IsAvailable)
            {
                _host.Recognizer.Start();   // dispara a mensagem de indisponivel
                return;
            }

            _pttPressedAt = DateTime.UtcNow;
            _pttStartedListening = !_host.Recognizer.IsListening;

            // teto de seguranca: se o "soltar" se perder, a escuta nao fica aberta para sempre
            StartListening(TimeSpan.FromSeconds(60), byPtt: true);
            _host.Logger.Information("PTT pressionado ({Binding})", _host.Ptt.Binding.Display);
        });
    }

    /// <summary>
    /// Segurar e soltar: para de escutar quando o botao sobe.
    /// Toque curto (menos de 350 ms): alterna — a escuta continua pela janela normal (ListenSeconds)
    /// e um novo toque encerra. Serve tanto para botao do volante quanto para tecla.
    /// </summary>
    private void OnPttReleased()
    {
        _dispatcher.BeginInvoke(() =>
        {
            var held = DateTime.UtcNow - _pttPressedAt;
            if (held < TimeSpan.FromMilliseconds(350))
            {
                if (_pttStartedListening)
                {
                    _listeningByPtt = false;
                    _listenTimer.Stop();
                    _listenTimer.Interval = TimeSpan.FromSeconds(Math.Max(1, _host.Config.ListenSeconds));
                    _listenTimer.Start();
                    VoiceDetailText = "Ouvindo… fale agora.";
                    return;
                }

                StopListening("Escuta encerrada.");
                return;
            }

            if (!_listeningByPtt) return;
            StopListening("Escuta encerrada.");
        });
    }

    private void TogglePttCapture()
    {
        if (_host.Ptt.IsCapturing)
        {
            _host.Ptt.CancelCapture();
            return;
        }

        _host.Ptt.BeginCapture();
        PttButtonText = "Cancelar";
        PttText = "Pressione a tecla ou o botão do volante… (Esc cancela)";
        VoiceDetailText = "Aguardando a tecla ou o botão do volante…";
    }

    private void OnPttCaptured(PttBinding binding)
    {
        _dispatcher.BeginInvoke(() =>
        {
            _host.SetPttBinding(binding);
            PttButtonText = "Definir";
            PttText = binding.Display;
            VoiceDetailText = $"Push-to-talk: {binding.Display}. Segure para falar.";
            if (_host.Recognizer.IsListening) _host.Recognizer.Stop();
        });
    }

    private void OnHostConfigChanged()
    {
        InputDeviceText = _host.InputDeviceName;
        OutputDeviceText = _host.OutputDeviceName;
        AiStatusText = _host.AiStatusShort;
        RefreshVoiceStatus();
        if (_overlay is not null)
        {
            ApplyOverlayPlacement();
            _host.Logger.Information("Overlay: posição {Position}, tela {Screen}", OverlayLayout.Normalize(_host.Config.OverlayPosition), _host.Config.OverlayScreen);
        }
    }

    /// <summary>Chamado depois que a janela de Configuracao fecha (os dispositivos mudam sem passar pelo ApplyConfig).</summary>
    public void RefreshFromHost()
    {
        InputDeviceText = _host.InputDeviceName;
        OutputDeviceText = _host.OutputDeviceName;
        AiStatusText = _host.AiStatusShort;
        PttText = _host.Ptt.Binding.Display;
        RefreshVoiceStatus();
    }

    private void OnPttCaptureCancelled()
    {
        _dispatcher.BeginInvoke(() =>
        {
            PttButtonText = "Definir";
            PttText = _host.Ptt.Binding.Display;
            VoiceDetailText = "Captura do push-to-talk cancelada.";
        });
    }

    private void ClearPtt()
    {
        if (_host.Ptt.IsCapturing) _host.Ptt.CancelCapture();
        _host.SetPttBinding(PttBinding.None);
        PttText = _host.Ptt.Binding.Display;
        PttButtonText = "Definir";
        VoiceDetailText = "Push-to-talk removido: use o botão Ouvir para falar.";
    }

    private void OnRecognized(string text)
    {
        _dispatcher.BeginInvoke(() =>
        {
            // nao encerra a escuta: no hold-to-talk o piloto pode falar varias frases antes de soltar
            Ask(text);
        });
    }

    private void OnRecognizerFailed(string message)
    {
        _dispatcher.BeginInvoke(() =>
        {
            _listenTimer.Stop();
            ListeningVisibility = Visibility.Collapsed;
            // a mensagem completa vai para a resposta; o rotulo fica curto e neutro
            VoiceDetailText = "Reconhecimento indisponível: veja a mensagem na resposta abaixo.";
            LastAnswerText = message;
            _host.Logger.Warning("Reconhecimento de voz indisponível: {Message}", message);
        });
    }

    public void Ask(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        LastCommandText = text.Trim();
        QuestionText = "";

        if (IsApplyPlanPhrase(text))
        {
            var ok = _host.PlanAuto.TryArm(out var msg);
            LastAnswerText = msg;
            _host.Logger.Information("Aplicar plano no box -> {Ok}: {Msg}", ok, msg);
            _host.Synth.Speak(msg);
            return;
        }

        // durante a espera da oferta do plano, "silêncio"/"fala só nas retas"/"volta a falar" sao comandos de voz
        // (exceto "pode falar", que ali e a resposta "sim" para ouvir o plano)
        if (_awaitingPlanAnswer && DateTime.Now <= _planAnswerDeadline)
        {
            var voiceBeforeOffer = VoiceCommandParser.Parse(text);
            var soundsLikeOfferYes = voiceBeforeOffer == VoiceCommand.Normal &&
                                     (IntentParser.Normalize(text).Contains("pode falar", StringComparison.Ordinal));
            if (voiceBeforeOffer != VoiceCommand.None && !soundsLikeOfferYes)
            {
                _awaitingPlanAnswer = false;
                ApplyVoiceCommand(voiceBeforeOffer, text);
                return;
            }
        }

        if (_awaitingPlanAnswer && DateTime.Now <= _planAnswerDeadline)
        {
            _awaitingPlanAnswer = false;
            var answer = PlanOfferCoordinator.InterpretAnswer(text);
            if (answer == PlanAnswer.Yes)
            {
                var planReply = _host.Router.Route("como esta o plano");
                var textAnswer = planReply.Answer;
                if (_host.PlanAuto.AutoApplyEnabled && _host.PlanAuto.TryArm(out var autoMsg) && autoMsg.Length > 0)
                {
                    textAnswer += " " + autoMsg;
                }

                PublishAnswer(planReply with { Answer = textAnswer });
                return;
            }

            if (answer == PlanAnswer.No)
            {
                LastAnswerText = "Tudo bem. É só perguntar: como está o plano, quando quiser.";
                _host.Logger.Information("Oferta do plano recusada: {Text}", text);
                _host.Synth.Speak(LastAnswerText);
                return;
            }

            // respondeu outra coisa: segue o fluxo normal (e atende o que o piloto pediu)
        }

        var voiceCommand = VoiceCommandParser.Parse(text);
        if (voiceCommand != VoiceCommand.None)
        {
            ApplyVoiceCommand(voiceCommand, text);
            return;
        }

        var overlayFieldCommand = OverlayFieldCommandParser.Parse(text);
        if (overlayFieldCommand.Action != OverlayFieldAction.None)
        {
            ApplyOverlayFieldCommand(overlayFieldCommand, text);
            return;
        }

        var cornerCommand = CornerCommandParser.Parse(text, out var cornerNumber);
        if (cornerCommand != CornerCommand.None)
        {
            ApplyCornerCommand(cornerCommand, cornerNumber, text);
            return;
        }

        var result = _host.Router.Route(text);

        if (!result.Understood && _host.Ai is not null)
        {
            // determinístico não entendeu: consulta a IA local sem travar a interface
            LastAnswerText = "Consultando o assistente…";
            _ = AskWithAiAsync(text.Trim());
            return;
        }

        PublishAnswer(result);
        if (result.Feedback is not null && result.Intent == EngineerIntent.CarCommand)
        {
            _host.PlanAuto.OnManualCommand(_host.Commands.LastRequestKind);
        }
    }

    /// <summary>
    /// Resposta direta: no modo normal fala na hora; no silêncio / "só nas retas" avalia o trecho -
    /// se for calmo (fora de freada/curva forte) fala; senão guarda e fala na próxima reta/trecho calmo.
    /// O texto aparece na tela na hora de qualquer forma.
    /// </summary>
    private void SpeakAnswer(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        var now = DateTimeOffset.Now;
        if (_answerGate.Offer(text, _state.Telemetry, _voiceMode, _straight.IsStraight, now, out var speakNow) && speakNow is not null)
        {
            _host.Synth.Speak(speakNow);
            return;
        }

        _host.Logger.Information("Resposta adiada para trecho calmo/reta: {Text}", text);
    }

    /// <summary>"Para de corrigir a curva 4" / "volta a corrigir a curva 4" / "limpa as curvas": guarda a preferência do coach.</summary>
    private void ApplyCornerCommand(CornerCommand command, int corner, string spoken)
    {
        var track = _state.Telemetry.TrackName ?? "";
        string reply;
        if (command == CornerCommand.Clear)
        {
            var muted = _host.CoachPreferences.MutedCorners(track);
            foreach (var c in muted.ToList()) _host.CoachPreferences.SetMuted(track, c, false);
            reply = muted.Count == 0 ? "Não tinha nenhuma curva silenciada." : "Pronto: voltei a corrigir todas as curvas.";
        }
        else if (corner <= 0)
        {
            reply = "Não entendi qual curva. Diga, por exemplo: para de corrigir a curva 4.";
        }
        else if (command == CornerCommand.Mute)
        {
            _host.CoachPreferences.SetMuted(track, corner, true);
            reply = $"Certo: não falo mais da curva {corner}. Para voltar a corrigir, diga: volta a corrigir a curva {corner}.";
        }
        else
        {
            _host.CoachPreferences.SetMuted(track, corner, false);
            reply = $"Voltei a falar da curva {corner}.";
        }

        LastAnswerText = reply;
        _host.Logger.Information("Coach de curvas: {Command} {Corner} ({Spoken}) -> {Reply}", command, corner, spoken, reply);
        _host.Synth.Speak(reply);
    }

    /// <summary>Campos da legenda por voz: "mostra combustivel na legenda", "tira incidentes da legenda", "legenda completa/compacta".</summary>
    private void ApplyOverlayFieldCommand(OverlayFieldCommand command, string spoken)
    {
        var current = _host.Config.OverlayFields;
        var updated = command.Action switch
        {
            OverlayFieldAction.Enable => OverlayFieldSet.Set(current, command.FieldId, true),
            OverlayFieldAction.Disable => OverlayFieldSet.Set(current, command.FieldId, false),
            OverlayFieldAction.Complete => OverlayFieldSet.AllCsv,
            OverlayFieldAction.Compact => OverlayFieldSet.Compact,
            _ => current,
        };
        var word = OverlayFieldSet.LabelOf(command.FieldId);
        var reply = command.Action switch
        {
            OverlayFieldAction.Enable => $"Certo: {word} na legenda.",
            OverlayFieldAction.Disable => $"Certo: tirei {word} da legenda.",
            OverlayFieldAction.Complete => "Legenda completa: todos os dados ligados.",
            OverlayFieldAction.Compact => "Legenda compacta: só o plano e a última resposta.",
            _ => "",
        };

        _host.Config.OverlayFields = updated;
        try
        {
            _host.Config.Save();
        }
        catch (Exception ex)
        {
            _host.Logger.Warning(ex, "Falha ao salvar os campos da legenda");
        }

        _host.Logger.Information("Legenda: {Action} {Field} ({Spoken}) -> {Reply} [{Fields}]", command.Action, command.FieldId, spoken, reply, updated);
        UpdateOverlay();
        LastAnswerText = reply;
        SpeakAnswer(reply);
    }

    /// <summary>Liga/desliga a legenda flutuante sobre o jogo (janela transparente sempre no topo; nada vai para o simulador).</summary>
    private void SetOverlay(bool visible, bool persist = true)
    {
        if (visible)
        {
            if (_overlay is null)
            {
                _overlay = new OverlayWindow();
                _overlay.Moved += OnOverlayMoved;
            }

            if (!_overlay.IsVisible) _overlay.Show();
            ApplyOverlayPlacement();
            UpdateOverlay();
        }
        else
        {
            _overlay?.Hide();
        }

        if (persist && _host.Config.OverlayVisible != visible)
        {
            _host.Config.OverlayVisible = visible;
            try
            {
                _host.Config.Save();
            }
            catch (Exception ex)
            {
                _host.Logger.Warning(ex, "Falha ao salvar a preferência da legenda");
            }
        }
    }

    /// <summary>Aplica a posicao/tela escolhidas em Configuracao (ou a Personalizada arrastada).</summary>
    private void ApplyOverlayPlacement()
    {
        _overlay?.ApplyPlacement(_host.Config.OverlayPosition, _host.Config.OverlayScreen, _host.Config.OverlayX, _host.Config.OverlayY);
    }

    /// <summary>Piloto arrastou a legenda: vira "Personalizada" com as coordenadas e fica guardado.</summary>
    private void OnOverlayMoved(int x, int y)
    {
        _host.Config.OverlayPosition = OverlayLayout.Custom;
        _host.Config.OverlayX = x;
        _host.Config.OverlayY = y;
        try
        {
            _host.Config.Save();
        }
        catch (Exception ex)
        {
            _host.Logger.Warning(ex, "Falha ao salvar a posição da legenda");
        }

        _host.Logger.Information("Overlay: posição personalizada salva ({X},{Y})", x, y);
        LastAnswerText = "Legenda movida para a posição personalizada.";
    }

    private void UpdateOverlay()
    {
        if (_overlay is null) return;
        var fields = OverlayFieldSet.Parse(_host.Config.OverlayFields);

        var plan = fields.Contains("plan") ? PlanText : "";
        var answer = fields.Contains("answer") ? LastAnswerText : "";

        var dataParts = new List<string>();
        if (fields.Contains("fuel"))
        {
            var fuel = new List<string>();
            if (!string.IsNullOrWhiteSpace(FuelText) && FuelText != "—") fuel.Add($"Combustível: {FuelText} L");
            if (!string.IsNullOrWhiteSpace(AutonomyText) && AutonomyText.StartsWith('+')) fuel.Add(AutonomyText);
            if (!string.IsNullOrWhiteSpace(LapsRemainingText) && LapsRemainingText != "—") fuel.Add($"faltam {LapsRemainingText} voltas");
            if (fuel.Count > 0) dataParts.Add(string.Join(" · ", fuel));
        }

        if (fields.Contains("times") && !string.IsNullOrWhiteSpace(LapTimesText) && LapTimesText != "—")
        {
            dataParts.Add(LapTimesText);
        }

        var statusParts = new List<string>();
        if (fields.Contains("lap"))
        {
            if (!string.IsNullOrWhiteSpace(SessionText)) statusParts.Add(SessionText);
            if (!string.IsNullOrWhiteSpace(PositionText) && PositionText != "—") statusParts.Add(PositionText);
        }

        if (fields.Contains("relatives") && !string.IsNullOrWhiteSpace(RelativeText)) statusParts.Add(RelativeText);
        if (fields.Contains("incidents") && !string.IsNullOrWhiteSpace(IncidentText)) statusParts.Add(IncidentText);

        _overlay.SetContent(plan, answer, string.Join(" · ", dataParts), string.Join(" · ", statusParts));
    }

    /// <summary>Silêncio / só nas retas / normal: muda como o engenheiro fala (só o app; nada vai para o simulador).</summary>
    private void ApplyVoiceCommand(VoiceCommand command, string spoken)
    {
        if (command is VoiceCommand.ShowOverlay or VoiceCommand.HideOverlay)
        {
            var show = command == VoiceCommand.ShowOverlay;
            SetOverlay(show);
            var overlayReply = show ? "Legenda ligada." : "Legenda desligada.";
            LastAnswerText = overlayReply;
            _host.Logger.Information("Overlay: {Command} ({Spoken}) -> {Reply}", command, spoken, overlayReply);
            _host.Synth.Speak(overlayReply);
            return;
        }

        _voiceMode = command switch
        {
            VoiceCommand.Mute => SpeechMode.Mute,
            VoiceCommand.StraightsOnly => SpeechMode.StraightsOnly,
            _ => SpeechMode.Normal,
        };

        VoiceModeText = _voiceMode switch
        {
            SpeechMode.Mute => "SILENCIADO",
            SpeechMode.StraightsOnly => "SÓ EM RETAS",
            _ => "",
        };
        VoiceModeVisibility = _voiceMode == SpeechMode.Normal ? Visibility.Collapsed : Visibility.Visible;

        var reply = _voiceMode switch
        {
            SpeechMode.Mute => _host.Config.CriticalAlertsInSilence
                ? "Silêncio ativado. Só avisos críticos de segurança."
                : "Silêncio ativado. Nenhum aviso será falado.",
            SpeechMode.StraightsOnly => "Certo: falo só nas retas, e avisos críticos falam na hora.",
            _ => "Voz normal de volta.",
        };

        LastAnswerText = reply;
        _host.Logger.Information("Modo de voz: {Command} ({Spoken}) -> {Text}", command, spoken, reply);
        _host.Synth.Speak(reply);
    }

    private static readonly string[] ApplyPlanPhrases =
    {
        "aplica o plano", "aplica o planejamento", "marca o plano no box", "marca o plano", "marca a proxima parada",
        "prepara a proxima parada", "marca o box pelo plano", "reativa o plano", "ativa o plano no box",
    };

    private static bool IsApplyPlanPhrase(string? text)
    {
        var normalized = IntentParser.Normalize(text);
        return normalized.Length > 0 && ApplyPlanPhrases.Any(p => normalized.Contains(p, StringComparison.Ordinal));
    }

    private void OnPlanAutoAnnounced(string message)
    {
        _dispatcher.BeginInvoke(() =>
        {
            _host.Logger.Information("Plano automático: {Message}", message);
            LastAnswerText = message;
            _host.Synth.Speak(message);
        });
    }

    private async Task AskWithAiAsync(string text)
    {
        try
        {
            var reply = await _host.Ai!.AskAsync(text, FactSheet.Build(_state));
            _ = _dispatcher.BeginInvoke(() =>
            {
                LastAnswerText = reply.Answer;
                var source = reply.FromLlm ? "IA" : "determinístico";
                var intents = reply.Intents.Count == 0 ? "Unknown" : string.Join(",", reply.Intents);
                _host.Logger.Information("Comando [{Intent}] ({Source}) {Text} -> {Answer}", intents, source, text, reply.Answer);
                SpeakAnswer(reply.Answer);
                if (reply.Intents.Contains(EngineerIntent.GetSessionReport))
                {
                    try
                    {
                        WriteReportFile(_state.Telemetry);
                    }
                    catch (Exception ex)
                    {
                        _host.Logger.Warning(ex, "Falha ao gravar o relatório em arquivo");
                    }
                }
            });
        }
        catch (Exception ex)
        {
            _host.Logger.Warning(ex, "Falha no assistente de IA; resposta determinística mantida");
            _ = _dispatcher.BeginInvoke(() =>
            {
                LastAnswerText = "Não entendi. Experimente perguntar: quanto combustível tenho?";
            });
        }
    }


    private void PublishAnswer(RouteResult result)
    {
        LastAnswerText = result.Answer;
        _host.Logger.Information("Comando [{Intent}] {Text} -> {Answer}", result.Intent, LastCommandText, result.Answer);
        SpeakAnswer(result.Answer);
        if (result.Intent == EngineerIntent.GetSessionReport)
        {
            try
            {
                WriteReportFile(_state.Telemetry);
            }
            catch (Exception ex)
            {
                _host.Logger.Warning(ex, "Falha ao gravar o relatório em arquivo");
            }
        }
    }

    private void TestVoice()
    {
        const string phrase = "Teste de voz do engenheiro. Tudo certo com a síntese de voz.";
        if (!_host.Synth.IsAvailable)
        {
            LastAnswerText = _host.Synth.StatusMessage;
            return;
        }

        _host.Synth.Speak(phrase);
        LastAnswerText = "Teste de voz enviado ao Windows: “Teste de voz do engenheiro…”";
        VoiceStatusText = $"Voz: {_host.Synth.ActiveVoiceName}";
    }

    public void Dispose()
    {
        _listenTimer.Stop();
        _speechTimer.Stop();
        _alertHideTimer.Stop();
        _host.SnapshotArrived -= OnSnapshotArrived;
        _host.Commands.Changed -= OnCommandFeedback;
        _host.Ptt.Pressed -= OnPttPressed;
        _host.Ptt.Released -= OnPttReleased;
        _host.ConfigChanged -= OnHostConfigChanged;
        _host.PlanAuto.Announced -= OnPlanAutoAnnounced;
        _host.Ptt.CaptureCompleted -= OnPttCaptured;
        _host.Ptt.CaptureCancelled -= OnPttCaptureCancelled;
        _host.Recognizer.Recognized -= OnRecognized;
        _host.Recognizer.Failed -= OnRecognizerFailed;
        if (_overlay is not null) _overlay.Moved -= OnOverlayMoved;
        try
        {
            _overlay?.Close();
        }
        catch (Exception)
        {
            // janela ja fechada
        }
    }
}
