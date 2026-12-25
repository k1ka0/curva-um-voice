using System.Windows;
using System.Windows.Threading;
using iRacingAssist.Core.Commands;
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
    private readonly Dispatcher _dispatcher;
    private readonly DispatcherTimer _listenTimer;
    private RaceEngineerState _state = new();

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

        AskCommand = new RelayCommand(_ => Ask(QuestionText));
        ListenCommand = new RelayCommand(_ => ToggleListening());
        TestVoiceCommand = new RelayCommand(_ => TestVoice());
        DemoCommand = new RelayCommand(_ => _host.ToggleDemo());
        PrevInputCommand = new RelayCommand(_ => CycleInput(-1));
        NextInputCommand = new RelayCommand(_ => CycleInput(1));
        PrevOutputCommand = new RelayCommand(_ => CycleOutput(-1));
        NextOutputCommand = new RelayCommand(_ => CycleOutput(1));

        InputDeviceText = _host.InputDeviceName;
        OutputDeviceText = _host.OutputDeviceName;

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
    private string _voiceDetailText = "";
    public string VoiceDetailText { get => _voiceDetailText; private set => Set(ref _voiceDetailText, value); }
    private Visibility _listeningVisibility = Visibility.Collapsed;
    public Visibility ListeningVisibility { get => _listeningVisibility; private set => Set(ref _listeningVisibility, value); }
    private string _lastCommandText = "—";
    public string LastCommandText { get => _lastCommandText; private set => Set(ref _lastCommandText, value); }
    private string _lastAnswerText = "Pergunte algo como: quanto combustível tenho?";
    public string LastAnswerText { get => _lastAnswerText; private set => Set(ref _lastAnswerText, value); }
    private string _questionText = "";
    public string QuestionText { get => _questionText; set => Set(ref _questionText, value); }

    // ---------------------------------------------------------------------

    private void OnSnapshotArrived(TelemetrySnapshot snapshot)
    {
        _dispatcher.BeginInvoke(() => ApplySnapshot(snapshot));
    }

    private void ApplySnapshot(TelemetrySnapshot s)
    {
        _state = _host.Engineer.Process(s);
        var fuel = _state.Fuel;

        ConnectionKey = s.Mode switch
        {
            SourceMode.Demo => "demo",
            SourceMode.IRacing => "live",
            _ => "off",
        };
        ConnectionText = s.Mode switch
        {
            SourceMode.Demo => "MODO DEMONSTRAÇÃO",
            SourceMode.IRacing => "CONECTADO AO IRACING",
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

        _host.Commands.OnSnapshot(s);
        UpdateBoxState(s);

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
            VoiceDetailText = _host.InputDeviceSelectable
                ? $"Ouvindo {_host.InputDeviceName}. Ctrl+Shift+E ou botão Ouvir."
                : "O reconhecedor do Windows usa sempre o microfone padrão. Ctrl+Shift+E ou botão Ouvir.";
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
        InputDeviceText = _host.InputDeviceName;
        RefreshVoiceStatus();
    }

    private void CycleOutput(int direction)
    {
        _host.CycleOutputDevice(direction);
        OutputDeviceText = _host.OutputDeviceName;
    }

    public void ToggleListening()
    {
        if (_host.Recognizer.IsListening)
        {
            StopListening("Escuta encerrada.");
            return;
        }

        _host.Recognizer.Start();
        if (_host.Recognizer.IsListening)
        {
            _listenTimer.Stop();
            _listenTimer.Start();
            ListeningVisibility = Visibility.Visible;
            VoiceDetailText = "Ouvindo… fale agora.";
        }
    }

    private void StopListening(string message)
    {
        _listenTimer.Stop();
        if (_host.Recognizer.IsListening) _host.Recognizer.Stop();
        ListeningVisibility = Visibility.Collapsed;
        if (_host.Recognizer.IsAvailable) VoiceDetailText = message;
    }

    private void OnRecognized(string text)
    {
        _dispatcher.BeginInvoke(() =>
        {
            StopListening("Escuta encerrada.");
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
        var result = _host.Router.Route(text);
        LastCommandText = text.Trim();
        LastAnswerText = result.Answer;
        QuestionText = "";
        _host.Logger.Information("Comando [{Intent}] {Text} -> {Answer}", result.Intent, LastCommandText, result.Answer);
        _host.Synth.Speak(result.Answer);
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
        _host.SnapshotArrived -= OnSnapshotArrived;
        _host.Commands.Changed -= OnCommandFeedback;
        _host.Recognizer.Recognized -= OnRecognized;
        _host.Recognizer.Failed -= OnRecognizerFailed;
    }
}
