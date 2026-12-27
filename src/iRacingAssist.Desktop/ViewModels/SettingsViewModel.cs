using System.Diagnostics;
using System.IO;
using iRacingAssist.AI;
using iRacingAssist.Core.Config;
using iRacingAssist.Desktop.Services;
using iRacingAssist.Voice;

namespace iRacingAssist.Desktop.ViewModels;

/// <summary>Tela de Configuracao: edita uma copia dos valores e aplica tudo de uma vez no botao Salvar.</summary>
public sealed class SettingsViewModel : ObservableObject
{
    private readonly AppHost _host;
    private readonly IReadOnlyList<AudioDevice> _inputs;
    private readonly IReadOnlyList<AudioDevice> _outputs;
    private readonly List<string> _voices;
    private readonly List<string> _models;
    private readonly string[] _providers = { "OpenAI-compatível (llama-server, Groq, OpenRouter...)", "Ollama (/api/chat)" };

    private int _inputIndex, _outputIndex, _voiceIndex, _modelIndex, _providerIndex;
    private double _volume, _rate, _listenSeconds, _margin, _pitLoss;
    private bool _planOffer, _planAuto, _planAutoTires, _spotter, _criticalInSilence, _coachAuto;
    private bool _radio, _beeps, _history, _llmEnabled;
    private int _piperIndex;
    private bool _piperEngine, _piperBusy;
    private string _piperStatus = "";
    private readonly List<string> _screens;
    private int _overlayPosIndex, _overlayScreenIndex;
    private string _endpoint = "", _model = "", _apiKey = "", _timeoutText = "4000";
    private string _status = "", _probe = "", _pttText = "";

    public SettingsViewModel(AppHost host)
    {
        _host = host;
        _inputs = host.InputDevices;
        _outputs = host.OutputDevices;
        _inputIndex = Math.Max(0, IndexOfDevice(_inputs, host.InputDeviceName));
        _outputIndex = Math.Max(0, IndexOfDevice(_outputs, host.OutputDeviceName));

        _voices = SpeechSupport.Probe().PtBrVoices.ToList();
        _voiceIndex = Math.Max(0, _voices.FindIndex(v => string.Equals(v, host.Config.VoiceName, StringComparison.OrdinalIgnoreCase)));
        if (host.Config.VoiceName.Length == 0)
        {
            _voiceIndex = Math.Max(0, _voices.FindIndex(v => string.Equals(v, host.Synth.ActiveVoiceName, StringComparison.OrdinalIgnoreCase)));
        }

        _models = ListWhisperModels();
        _modelIndex = Math.Max(0, _models.FindIndex(m => string.Equals(m, host.Config.WhisperModel, StringComparison.OrdinalIgnoreCase)));
        if (host.Config.WhisperModel.Length == 0)
        {
            _modelIndex = Math.Max(0, _models.FindIndex(m => string.Equals(m, WhisperRecognizer.DefaultModelFileName, StringComparison.OrdinalIgnoreCase)));
        }

        var cfg = host.Config;
        _volume = cfg.SpeechVolume;
        _rate = cfg.SpeechRate;
        _listenSeconds = cfg.ListenSeconds;
        _margin = cfg.MarginLaps;
        _pitLoss = cfg.PitLossSeconds;
        _planOffer = cfg.PlanOfferEnabled;
        _planAuto = cfg.PlanAutoApply;
        _planAutoTires = cfg.PlanAutoApplyTires;
        _spotter = cfg.SpotterEnabled;
        _criticalInSilence = cfg.CriticalAlertsInSilence;
        _coachAuto = cfg.CoachAutoEnabled;
        _radio = cfg.RadioEffect;
        _beeps = cfg.RadioBeeps;
        _history = cfg.HistoryEnabled;
        _llmEnabled = cfg.LlmEnabled;
        _providerIndex = string.Equals(cfg.LlmProvider, "ollama", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        _endpoint = cfg.LlmEndpoint ?? "";
        _model = cfg.LlmModel ?? "";
        _apiKey = cfg.LlmApiKey ?? "";
        _timeoutText = cfg.LlmTimeoutMs.ToString();
        _pttText = host.Ptt.Binding.Display;
        _piperIndex = Math.Max(0, PiperVoices.All.ToList().FindIndex(v => string.Equals(v.Id, host.Config.PiperVoice, StringComparison.OrdinalIgnoreCase)));
        _piperEngine = string.Equals(host.Config.TtsEngine, "piper", StringComparison.OrdinalIgnoreCase);
        _piperStatus = PiperStatusFor(PiperVoices.All[_piperIndex]);
        _overlayPosIndex = OverlayLayout.IndexOf(host.Config.OverlayPosition);
        _screens = MonitorLabels();
        _overlayScreenIndex = Math.Clamp(host.Config.OverlayScreen, 0, _screens.Count - 1);
        OverlayFieldItems = OverlayFieldSet.All
            .Select(field => new OverlayFieldItem(field, OverlayFieldSet.IsOn(host.Config.OverlayFields, field.Id)))
            .ToList();

        PrevInputCommand = new RelayCommand(_ => CycleDevice(ref _inputIndex, _inputs.Count, 1, nameof(InputText)));
        NextInputCommand = new RelayCommand(_ => CycleDevice(ref _inputIndex, _inputs.Count, -1, nameof(InputText)));
        PrevOutputCommand = new RelayCommand(_ => CycleDevice(ref _outputIndex, _outputs.Count, 1, nameof(OutputText)));
        NextOutputCommand = new RelayCommand(_ => CycleDevice(ref _outputIndex, _outputs.Count, -1, nameof(OutputText)));
        PrevVoiceCommand = new RelayCommand(_ => Cycle(ref _voiceIndex, _voices.Count, 1, nameof(VoiceText)));
        NextVoiceCommand = new RelayCommand(_ => Cycle(ref _voiceIndex, _voices.Count, -1, nameof(VoiceText)));
        PrevModelCommand = new RelayCommand(_ => Cycle(ref _modelIndex, _models.Count, 1, nameof(WhisperModelText)));
        NextModelCommand = new RelayCommand(_ => Cycle(ref _modelIndex, _models.Count, -1, nameof(WhisperModelText)));
        PrevProviderCommand = new RelayCommand(_ => Cycle(ref _providerIndex, _providers.Length, 1, nameof(ProviderText)));
        NextProviderCommand = new RelayCommand(_ => Cycle(ref _providerIndex, _providers.Length, -1, nameof(ProviderText)));
        ToggleRadioCommand = new RelayCommand(_ => { RadioOn = !RadioOn; });
        ToggleBeepsCommand = new RelayCommand(_ => { BeepsOn = !BeepsOn; });
        ToggleHistoryCommand = new RelayCommand(_ => { HistoryOn = !HistoryOn; });
        TogglePlanOfferCommand = new RelayCommand(_ => { PlanOfferOn = !PlanOfferOn; });
        TogglePlanAutoCommand = new RelayCommand(_ => { PlanAutoOn = !PlanAutoOn; });
        TogglePlanAutoTiresCommand = new RelayCommand(_ => { PlanAutoTiresOn = !PlanAutoTiresOn; });
        ToggleSpotterCommand = new RelayCommand(_ => { SpotterOn = !SpotterOn; });
        ToggleCriticalInSilenceCommand = new RelayCommand(_ => { CriticalInSilenceOn = !CriticalInSilenceOn; });
        ToggleCoachAutoCommand = new RelayCommand(_ => { CoachAutoOn = !CoachAutoOn; });
        ToggleLlmCommand = new RelayCommand(_ => { LlmOn = !LlmOn; });
        ToggleEngineCommand = new RelayCommand(_ => { if (!_piperBusy) PiperEngineOn = !PiperEngineOn; });
        PrevPiperVoiceCommand = new RelayCommand(_ => CyclePiperVoice(1));
        NextPiperVoiceCommand = new RelayCommand(_ => CyclePiperVoice(-1));
        DownloadPiperCommand = new RelayCommand(async _ => await DownloadPiperAsync());
        PrevOverlayPositionCommand = new RelayCommand(_ => CycleOverlayPosition(1));
        NextOverlayPositionCommand = new RelayCommand(_ => CycleOverlayPosition(-1));
        PrevOverlayScreenCommand = new RelayCommand(_ => CycleOverlayScreen(1));
        NextOverlayScreenCommand = new RelayCommand(_ => CycleOverlayScreen(-1));
        PttCaptureCommand = new RelayCommand(_ => StartPttCapture());
        PttCancelCommand = new RelayCommand(_ => { if (_host.Ptt.IsCapturing) _host.Ptt.CancelCapture(); });
        PttClearCommand = new RelayCommand(_ => ClearPtt());
        TestConnectionCommand = new RelayCommand(async _ => await TestConnectionAsync());
        SaveCommand = new RelayCommand(_ => Save());
        OpenDataFolderCommand = new RelayCommand(_ => OpenFolder(AppPaths.LocalRoot));
        OpenLogsCommand = new RelayCommand(_ => OpenFolder(AppPaths.LogsDirectory));
        DiagnosticCommand = new RelayCommand(_ => RunDiagnostic());

        _host.Ptt.CaptureCompleted += OnPttCaptured;
        _host.Ptt.CaptureCancelled += OnPttCancelled;
    }

    public void Detach()
    {
        _host.Ptt.CaptureCompleted -= OnPttCaptured;
        _host.Ptt.CaptureCancelled -= OnPttCancelled;
        if (_host.Ptt.IsCapturing) _host.Ptt.CancelCapture();
    }

    // ——— legenda (overlay): posicao na tela e monitor ———
    public string OverlayPositionText => OverlayLayout.Presets[_overlayPosIndex].Label;
    public string OverlayScreenText => _screens[_overlayScreenIndex];
    public IReadOnlyList<OverlayFieldItem> OverlayFieldItems { get; }
    public string OverlayHintText =>
        "Ligue/desligue por voz: \"mostra a legenda\" / \"esconde a legenda\". Para posição livre, arraste a legenda com o mouse — ela vira \"Personalizada (arrastada)\" e fica guardada.";

    private static List<string> MonitorLabels()
    {
        var monitors = Monitors.All();
        var labels = new List<string>();
        for (var i = 0; i < monitors.Count; i++) labels.Add($"Tela {i + 1} — {monitors[i].Label}");
        if (labels.Count == 0) labels.Add("Tela principal");
        return labels;
    }

    private void CycleOverlayPosition(int delta)
    {
        _overlayPosIndex = (_overlayPosIndex + delta + OverlayLayout.Presets.Count) % OverlayLayout.Presets.Count;
        Raise(nameof(OverlayPositionText));
    }

    private void CycleOverlayScreen(int delta)
    {
        _overlayScreenIndex = (_overlayScreenIndex + delta + _screens.Count) % _screens.Count;
        Raise(nameof(OverlayScreenText));
    }

    // ——— voz neural Piper (sherpa-onnx) ———
    public bool PiperEngineOn
    {
        get => _piperEngine;
        set
        {
            if (Set(ref _piperEngine, value)) Raise(nameof(EngineText));
        }
    }

    public string EngineText => _piperEngine ? "Piper — voz neural local" : "Windows (SAPI)";
    public PiperVoice SelectedPiperVoice => PiperVoices.All[_piperIndex];
    public string PiperVoiceText => $"{SelectedPiperVoice.Label} — {SelectedPiperVoice.Description}";
    public string PiperStatusText { get => _piperStatus; set { if (Set(ref _piperStatus, value)) Raise(nameof(PiperDownloadText)); } }
    public string PiperDownloadText => _piperBusy ? "Baixando…" : $"Baixar voz Piper ({SelectedPiperVoice.SizeMb} MB)";

    private static string PiperStatusFor(PiperVoice voice) =>
        PiperVoices.IsInstalled(voice)
            ? $"Voz {voice.Label}: instalada em models\\tts (funciona offline)."
            : $"Voz {voice.Label}: não baixada — o botão ao lado baixa uma vez (precisa de internet; não vem no instalador).";

    private void CyclePiperVoice(int delta)
    {
        if (_piperBusy) return;
        _piperIndex = (_piperIndex + delta + PiperVoices.All.Count) % PiperVoices.All.Count;
        PiperStatusText = PiperStatusFor(SelectedPiperVoice);
        Raise(nameof(PiperVoiceText));
        Raise(nameof(PiperDownloadText));
    }

    private async Task DownloadPiperAsync()
    {
        if (_piperBusy) return;
        var voice = SelectedPiperVoice;
        _piperBusy = true;
        Raise(nameof(PiperDownloadText));
        PiperStatusText = $"Baixando a voz {voice.Label} ({voice.SizeMb} MB)…";
        var progress = new Progress<string>(message => PiperStatusText = message);
        var (ok, message) = await PiperVoiceInstaller.DownloadAsync(voice, progress);
        _piperBusy = false;
        PiperStatusText = ok ? $"{message} — funciona offline; ative em Salvar." : message;
        Raise(nameof(PiperDownloadText));
    }

    // ——— dispositivos / voz / modelo ———
    public string InputText => _inputs.Count > 0 ? _inputs[_inputIndex].Name : AudioDevices.DefaultLabel;
    public string OutputText => _outputs.Count > 0 ? _outputs[_outputIndex].Name : AudioDevices.DefaultLabel;
    public string VoiceText => _voices.Count > 0 ? _voices[_voiceIndex] : "(nenhuma voz pt-BR instalada)";
    public string WhisperModelText => _models.Count > 0 ? _models[_modelIndex] : "(nenhum modelo em models, usando WinRT)";
    public string ProviderText => _providers[_providerIndex];

    public IReadOnlyList<string> WhisperModels => _models;

    // ——— valores pendentes ———
    public double Volume { get => _volume; set { if (Set(ref _volume, value)) Raise(nameof(VolumeLabel)); } }
    public string VolumeLabel => $"{(int)Math.Round(_volume)}%";
    public double Rate { get => _rate; set { if (Set(ref _rate, value)) Raise(nameof(RateLabel)); } }
    public string RateLabel => _rate > 0 ? $"+{_rate:0}" : $"{_rate:0}";
    public double ListenSeconds { get => _listenSeconds; set { if (Set(ref _listenSeconds, Math.Round(value))) Raise(nameof(ListenSecondsLabel)); } }
    public string ListenSecondsLabel => $"{(int)Math.Round(_listenSeconds)} s";
    public double Margin { get => _margin; set { if (Set(ref _margin, Math.Round(value, 2))) Raise(nameof(MarginLabel)); } }
    public string MarginLabel => _margin.ToString("0.##").Replace('.', ',') + " volta(s)";
    public double PitLossSeconds { get => _pitLoss; set { if (Set(ref _pitLoss, Math.Round(value / 5) * 5)) Raise(nameof(PitLossLabel)); } }
    public string PitLossLabel => $"{_pitLoss:0} s";
    public bool PlanOfferOn { get => _planOffer; set { if (Set(ref _planOffer, value)) Raise(nameof(PlanOfferText)); } }
    public string PlanOfferText => _planOffer ? "Ligado" : "Desligado";
    public bool PlanAutoOn { get => _planAuto; set { if (Set(ref _planAuto, value)) Raise(nameof(PlanAutoText)); } }
    public string PlanAutoText => _planAuto ? "Ligado" : "Desligado";
    public bool PlanAutoTiresOn { get => _planAutoTires; set { if (Set(ref _planAutoTires, value)) Raise(nameof(PlanAutoTiresText)); } }
    public string PlanAutoTiresText => _planAutoTires ? "Ligado" : "Desligado";
    public bool SpotterOn { get => _spotter; set { if (Set(ref _spotter, value)) Raise(nameof(SpotterText)); } }
    public string SpotterText => _spotter ? "Ligado" : "Desligado";
    public bool CriticalInSilenceOn { get => _criticalInSilence; set { if (Set(ref _criticalInSilence, value)) Raise(nameof(CriticalInSilenceText)); } }
    public string CriticalInSilenceText => _criticalInSilence ? "Ligado" : "Desligado";
    public bool CoachAutoOn { get => _coachAuto; set { if (Set(ref _coachAuto, value)) Raise(nameof(CoachAutoText)); } }
    public string CoachAutoText => _coachAuto ? "Ligado" : "Desligado";

    public bool RadioOn { get => _radio; set { if (Set(ref _radio, value)) Raise(nameof(RadioText)); } }
    public string RadioText => _radio ? "Ligado" : "Desligado";
    public bool BeepsOn { get => _beeps; set { if (Set(ref _beeps, value)) Raise(nameof(BeepsText)); } }
    public string BeepsText => _beeps ? "Ligado" : "Desligado";
    public bool HistoryOn { get => _history; set { if (Set(ref _history, value)) Raise(nameof(HistoryText)); } }
    public string HistoryText => _history ? "Ligado" : "Desligado";
    public bool LlmOn { get => _llmEnabled; set { if (Set(ref _llmEnabled, value)) Raise(nameof(LlmText)); } }
    public string LlmText => _llmEnabled ? "Ligada" : "Desligada";

    public string Endpoint { get => _endpoint; set => Set(ref _endpoint, value); }
    public string Model { get => _model; set => Set(ref _model, value); }
    public string ApiKey { get => _apiKey; set => Set(ref _apiKey, value); }
    public string TimeoutText { get => _timeoutText; set => Set(ref _timeoutText, value); }

    public string StatusText { get => _status; private set => Set(ref _status, value); }
    public string ProbeText { get => _probe; private set => Set(ref _probe, value); }
    public string PttText { get => _pttText; private set => Set(ref _pttText, value); }
    public bool IsProbing { get; private set; }

    public RelayCommand PrevInputCommand { get; }
    public RelayCommand NextInputCommand { get; }
    public RelayCommand PrevOutputCommand { get; }
    public RelayCommand NextOutputCommand { get; }
    public RelayCommand PrevVoiceCommand { get; }
    public RelayCommand NextVoiceCommand { get; }
    public RelayCommand ToggleEngineCommand { get; }
    public RelayCommand PrevPiperVoiceCommand { get; }
    public RelayCommand NextPiperVoiceCommand { get; }
    public RelayCommand DownloadPiperCommand { get; }
    public RelayCommand PrevOverlayPositionCommand { get; }
    public RelayCommand NextOverlayPositionCommand { get; }
    public RelayCommand PrevOverlayScreenCommand { get; }
    public RelayCommand NextOverlayScreenCommand { get; }
    public RelayCommand PrevModelCommand { get; }
    public RelayCommand NextModelCommand { get; }
    public RelayCommand PrevProviderCommand { get; }
    public RelayCommand NextProviderCommand { get; }
    public RelayCommand ToggleRadioCommand { get; }
    public RelayCommand ToggleBeepsCommand { get; }
    public RelayCommand ToggleHistoryCommand { get; }
    public RelayCommand TogglePlanOfferCommand { get; }
    public RelayCommand TogglePlanAutoCommand { get; }
    public RelayCommand TogglePlanAutoTiresCommand { get; }
    public RelayCommand ToggleSpotterCommand { get; }
    public RelayCommand ToggleCriticalInSilenceCommand { get; }
    public RelayCommand ToggleCoachAutoCommand { get; }
    public RelayCommand ToggleLlmCommand { get; }
    public RelayCommand PttCaptureCommand { get; }
    public RelayCommand PttCancelCommand { get; }
    public RelayCommand PttClearCommand { get; }
    public RelayCommand TestConnectionCommand { get; }
    public RelayCommand SaveCommand { get; }
    public RelayCommand OpenDataFolderCommand { get; }
    public RelayCommand OpenLogsCommand { get; }
    public RelayCommand DiagnosticCommand { get; }

    private static List<string> ListWhisperModels()
    {
        try
        {
            if (!Directory.Exists(WhisperRecognizer.DefaultModelsDirectory)) return new List<string>();
            return Directory.GetFiles(WhisperRecognizer.DefaultModelsDirectory, "*.bin")
                .Select(Path.GetFileName)
                .Where(n => !string.IsNullOrEmpty(n))
                .Select(n => n!)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception)
        {
            return new List<string>();
        }
    }

    private static int IndexOfDevice(IReadOnlyList<AudioDevice> devices, string? name)
    {
        for (var i = 0; i < devices.Count; i++)
        {
            if (string.Equals(devices[i].Name, name, StringComparison.OrdinalIgnoreCase)) return i;
        }

        return -1;
    }

    private void Cycle(ref int index, int count, int direction, string property)
    {
        if (count <= 0) return;
        index = (index + direction + count) % count;
        Raise(property);
    }

    private void CycleDevice(ref int index, int count, int direction, string property)
    {
        if (count <= 0) return;
        index = (index + direction + count) % count;
        Raise(property);
    }

    private void StartPttCapture()
    {
        PttText = "Pressione a tecla ou o botão do volante… (Esc cancela)";
        _host.Ptt.BeginCapture();
    }

    private void OnPttCaptured(PttBinding binding)
    {
        // o MainViewModel ja salva o vinculo; aqui so atualizamos o texto da tela
        PttText = binding.Display;
        StatusText = $"PTT definido: {binding.Display}";
    }

    private void OnPttCancelled() => PttText = _host.Ptt.Binding.Display;

    private void ClearPtt()
    {
        _host.Config.PttBinding = "";
        _host.Config.ActiveListenKey = "";
        _host.Config.Save();
        _host.Ptt.ApplyBinding(PttBinding.Default);
        PttText = _host.Ptt.Binding.Display;
        StatusText = "PTT restaurado para o padrão (Ctrl+Shift+E).";
    }

    private LlmOptions BuildOptions()
    {
        var timeout = int.TryParse(TimeoutText.Trim(), out var parsed) ? Math.Clamp(parsed, 500, 60000) : 4000;
        return new LlmOptions
        {
            Provider = _providerIndex == 1 ? LlmProvider.Ollama : LlmProvider.OpenAiCompatible,
            Endpoint = Endpoint.Trim(),
            Model = Model.Trim(),
            ApiKey = ApiKey.Trim(),
            TimeoutMs = Math.Max(timeout, 8000),
        };
    }

    private async Task TestConnectionAsync()
    {
        if (IsProbing) return;
        IsProbing = true;
        ProbeText = "Testando…";
        try
        {
            var result = await LlmProbe.RunAsync(BuildOptions());
            var model = result.Model;
            if (model.Contains('\\') || model.Contains('/')) model = Path.GetFileName(model);
            ProbeText = result.Ok
                ? $"OK · modelo {model} · {result.LatencyMs} ms · {result.Detail}"
                : $"Falhou: {result.Detail}";
        }
        catch (Exception ex)
        {
            ProbeText = $"Falhou: {ex.Message}";
        }
        finally
        {
            IsProbing = false;
        }
    }

    public void Save()
    {
        if (!int.TryParse(TimeoutText.Trim(), out var timeout) || timeout < 500 || timeout > 60000)
        {
            StatusText = "Timeout inválido: informe entre 500 e 60000 ms.";
            return;
        }

        var current = _host.Config;
        var cfg = new AppConfig
        {
            ActiveListenKey = current.ActiveListenKey,
            PttBinding = current.PttBinding,
            StartInDemo = current.StartInDemo,
            InputDevice = current.InputDevice,
            OutputDevice = current.OutputDevice,
            MarginLaps = _margin,
            PitLossSeconds = _pitLoss,
            PlanOfferEnabled = _planOffer,
            PlanAutoApply = _planAuto,
            PlanAutoApplyTires = _planAutoTires,
            SpotterEnabled = _spotter,
            CriticalAlertsInSilence = _criticalInSilence,
            CoachAutoEnabled = _coachAuto,
            SpeechVolume = (int)Math.Round(_volume),
            SpeechRate = (int)Math.Round(_rate),
            VoiceName = _voices.Count > 0 ? VoiceText : "",
            TtsEngine = _piperEngine ? "piper" : "sapi",
            PiperVoice = SelectedPiperVoice.Id,
            OverlayVisible = current.OverlayVisible,
            OverlayPosition = OverlayLayout.Presets[_overlayPosIndex].Id,
            OverlayScreen = _overlayScreenIndex,
            OverlayX = current.OverlayX,
            OverlayY = current.OverlayY,
            OverlayFields = OverlayFieldSet.Normalize(string.Join(",", OverlayFieldItems.Where(i => i.On).Select(i => i.Id))),
            RadioEffect = _radio,
            RadioBeeps = _beeps,
            ListenSeconds = (int)Math.Round(_listenSeconds),
            HistoryEnabled = _history,
            WhisperModel = _models.Count > 0 ? WhisperModelText : "",
            LlmEnabled = _llmEnabled,
            LlmProvider = _providerIndex == 1 ? "ollama" : "openai",
            LlmEndpoint = Endpoint.Trim(),
            LlmModel = Model.Trim(),
            LlmApiKey = ApiKey.Trim(),
            LlmTimeoutMs = timeout,
        };

        _host.SetDevices(InputText, OutputText);
        _host.ApplyConfig(cfg);
        StatusText = _piperEngine && !PiperVoices.IsInstalled(SelectedPiperVoice)
            ? $"Configuração salva. A voz Piper '{SelectedPiperVoice.Label}' ainda não foi baixada — usando a voz do Windows até baixar."
            : "Configuração salva e aplicada.";
    }

    private void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            StatusText = $"Não abri a pasta: {ex.Message}";
        }
    }

    private void RunDiagnostic()
    {
        try
        {
            var report = DiagnosticReport.Build(_host, _host.Config);
            var path = DiagnosticReport.Save(report);
            StatusText = $"Diagnóstico salvo em {path}";
        }
        catch (Exception ex)
        {
            StatusText = $"Falha no diagnóstico: {ex.Message}";
        }
    }
}
