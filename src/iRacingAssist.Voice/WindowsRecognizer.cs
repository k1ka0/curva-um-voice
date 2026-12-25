using System.Speech.Recognition;

namespace iRacingAssist.Voice;

/// <summary>
/// Ditado em pt-BR pelo reconhecedor SAPI do Windows. Depende do pacote de Fala
/// pt-BR instalado: sem ele, IsAvailable e false e a interface explica o que falta.
/// </summary>
public sealed class WindowsRecognizer : ISpeechRecognizer
{
    private SpeechRecognitionEngine? _engine;

    public WindowsRecognizer()
    {
        var culture = SpeechSupport.FindPtBrCulture();
        IsAvailable = culture is not null;
        StatusMessage = IsAvailable
            ? "Reconhecimento pronto (Windows, pt-BR)"
            : SpeechSupport.MissingRecognizerMessage;
    }

    public bool IsAvailable { get; }
    public bool IsListening { get; private set; }
    public string StatusMessage { get; private set; }

    public event Action<string>? Recognized;
    public event Action<string>? Failed;

    public void Start()
    {
        if (IsListening) return;
        if (!IsAvailable)
        {
            Failed?.Invoke(SpeechSupport.MissingRecognizerMessage);
            return;
        }

        try
        {
            var culture = SpeechSupport.FindPtBrCulture();
            if (culture is null)
            {
                Failed?.Invoke(SpeechSupport.MissingRecognizerMessage);
                return;
            }

            var engine = new SpeechRecognitionEngine(culture);
            engine.LoadGrammar(new DictationGrammar());
            engine.SetInputToDefaultAudioDevice();
            engine.SpeechRecognized += OnRecognized;
            engine.RecognizeCompleted += OnCompleted;
            engine.RecognizeAsync(RecognizeMode.Multiple);
            _engine = engine;
            IsListening = true;
            StatusMessage = "Ouvindo...";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Falha ao iniciar o microfone: {ex.Message}";
            Failed?.Invoke(StatusMessage);
            Cleanup();
        }
    }

    public void Stop()
    {
        Cleanup();
        IsListening = false;
        StatusMessage = IsAvailable ? "Reconhecimento pronto (Windows, pt-BR)" : SpeechSupport.MissingRecognizerMessage;
    }

    private void Cleanup()
    {
        if (_engine is null) return;
        try
        {
            _engine.RecognizeAsyncCancel();
            _engine.SpeechRecognized -= OnRecognized;
            _engine.RecognizeCompleted -= OnCompleted;
            _engine.Dispose();
        }
        catch (Exception)
        {
        }
        finally
        {
            _engine = null;
        }
    }

    private void OnRecognized(object? sender, SpeechRecognizedEventArgs e)
    {
        var text = e.Result?.Text?.Trim();
        if (string.IsNullOrWhiteSpace(text)) return;
        Recognized?.Invoke(text);
    }

    private void OnCompleted(object? sender, RecognizeCompletedEventArgs e)
    {
        if (e.Error is not null && IsListening)
        {
            StatusMessage = $"Erro no reconhecimento: {e.Error.Message}";
            Failed?.Invoke(StatusMessage);
        }
    }

    public void Dispose() => Cleanup();
}
