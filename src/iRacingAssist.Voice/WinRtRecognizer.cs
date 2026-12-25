using Windows.Globalization;
using Windows.Media.SpeechRecognition;

namespace iRacingAssist.Voice;

/// <summary>
/// Reconhecimento pela API moderna do Windows (Windows.Media.SpeechRecognition), que usa o
/// pacote de Fala pt-BR instalado em Configuracoes > Idioma. E o caminho que funciona no
/// Windows 11: o System.Speech (SAPI desktop) nao recebe reconhecedor com esse pacote.
/// </summary>
public sealed class WinRtRecognizer : ISpeechRecognizer
{
    private const string LanguageTag = "pt-BR";
    private const string ReadyMessage = "Reconhecimento pronto (Windows, pt-BR)";
    private static readonly TimeSpan InitialSilenceTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan EndSilenceTimeout = TimeSpan.FromMilliseconds(400);
    private const string MicPermissionMessage =
        "O Windows bloqueou o microfone para aplicativos da área de trabalho. Ative em Configurações → Privacidade e segurança → Microfone: \"Permitir que aplicativos da área de trabalho acessem o microfone\".";

    private const string SpeechConsentMessage =
        "O Windows ainda não tem o consentimento de fala: ative Configurações → Privacidade e segurança → Fala → \"Reconhecimento de fala online\". O reconhecedor não inicia sem esse aceite.";

    private SpeechRecognizer? _recognizer;

    public WinRtRecognizer()
    {
        IsAvailable = IsSupported();
        StatusMessage = IsAvailable ? $"Reconhecimento pronto (Windows, {LanguageTag})" : SpeechSupport.MissingRecognizerMessage;
    }

    public static bool IsSupported()
    {
        try
        {
            return SpeechRecognizer.SupportedTopicLanguages
                .Any(l => l.LanguageTag.StartsWith("pt-BR", StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception)
        {
            return false;
        }
    }

    public bool IsAvailable { get; }
    public bool IsListening { get; private set; }
    public string StatusMessage { get; private set; }

    public event Action<string>? Recognized;
    public event Action<string>? Failed;

    /// <summary>Linha de diagnostico (o que o Windows devolveu) para o log da aplicacao.</summary>
    public event Action<string>? Diagnostic;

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
            var recognizer = new SpeechRecognizer(new Language(LanguageTag));
            recognizer.Constraints.Add(new SpeechRecognitionTopicConstraint(SpeechRecognitionScenario.Dictation, "dictation"));
            // o padrao de silencio inicial e curto (5 s) e encerra a sessao antes de o piloto falar
            recognizer.Timeouts.InitialSilenceTimeout = InitialSilenceTimeout;
            recognizer.Timeouts.EndSilenceTimeout = EndSilenceTimeout;
            recognizer.RecognitionQualityDegrading += (_, a) => Diagnostic?.Invoke($"qualidade caiu: {a.Problem}");
            var compiled = recognizer.CompileConstraintsAsync().AsTask().GetAwaiter().GetResult();
            if (compiled.Status != SpeechRecognitionResultStatus.Success)
            {
                StatusMessage = $"Não consegui preparar o reconhecedor: {compiled.Status}.";
                Failed?.Invoke(StatusMessage);
                recognizer.Dispose();
                return;
            }

            var session = recognizer.ContinuousRecognitionSession;
            session.ResultGenerated += OnResultGenerated;
            session.Completed += OnCompleted;
            _recognizer = recognizer;

            session.StartAsync().AsTask().GetAwaiter().GetResult();
            IsListening = true;
            StatusMessage = "Ouvindo...";
        }
        catch (Exception ex) when (IsSpeechConsentError(ex))
        {
            StatusMessage = SpeechConsentMessage;
            Failed?.Invoke(StatusMessage);
            Cleanup();
        }
        catch (UnauthorizedAccessException)
        {
            StatusMessage = MicPermissionMessage;
            Failed?.Invoke(StatusMessage);
            Cleanup();
        }
        catch (Exception ex) when (IsMicAccessError(ex))
        {
            StatusMessage = MicPermissionMessage;
            Failed?.Invoke(StatusMessage);
            Cleanup();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Falha ao iniciar o microfone: {ex.Message}";
            Failed?.Invoke(StatusMessage);
            Cleanup();
        }
    }

    /// <summary>0x80045509 = SPERR do reconhecedor para politica de privacidade de fala nao aceita.</summary>
    private static bool IsSpeechConsentError(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
        {
            if (e.HResult == unchecked((int)0x80045509)) return true;
            if (e.Message.Contains("privacy policy", StringComparison.OrdinalIgnoreCase)) return true;
        }

        return false;
    }

    private static bool IsMicAccessError(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
        {
            if (e.HResult == unchecked((int)0x80070005)) return true;   // E_ACCESSDENIED
            if (e.Message.Contains("microphone", StringComparison.OrdinalIgnoreCase) && e.Message.Contains("denied", StringComparison.OrdinalIgnoreCase)) return true;
        }

        return false;
    }

    public void Stop()
    {
        Cleanup();
        IsListening = false;
        StatusMessage = IsAvailable ? $"Reconhecimento pronto (Windows, {LanguageTag})" : SpeechSupport.MissingRecognizerMessage;
    }

    private void Cleanup()
    {
        var recognizer = _recognizer;
        _recognizer = null;
        if (recognizer is null) return;

        try
        {
            var session = recognizer.ContinuousRecognitionSession;
            session.ResultGenerated -= OnResultGenerated;
            session.Completed -= OnCompleted;
            if (IsListening)
            {
                session.StopAsync().AsTask().Wait(500);
            }
        }
        catch (Exception)
        {
            // encerrar o reconhecedor nao pode derrubar o app
        }
        finally
        {
            try
            {
                recognizer.Dispose();
            }
            catch (Exception)
            {
            }
        }
    }

    private void OnResultGenerated(SpeechContinuousRecognitionSession sender, SpeechContinuousRecognitionResultGeneratedEventArgs args)
    {
        var result = args.Result;
        if (result is null)
        {
            Diagnostic?.Invoke("resultado vazio");
            return;
        }

        var text = result.Text?.Trim() ?? "";
        Diagnostic?.Invoke($"resultado: status={result.Status} confianca={result.Confidence} texto={text}");

        if (result.Status != SpeechRecognitionResultStatus.Success) return;
        if (text.Length == 0) return;
        Recognized?.Invoke(text);
    }

    private void OnCompleted(SpeechContinuousRecognitionSession sender, SpeechContinuousRecognitionCompletedEventArgs args)
    {
        Diagnostic?.Invoke($"sessao encerrada pelo Windows: {args.Status}");
        if (!IsListening) return;
        IsListening = false;

        // silencio, pausa longa ou parada pedida sao fins normais da sessao
        if (args.Status is SpeechRecognitionResultStatus.Success
            or SpeechRecognitionResultStatus.UserCanceled
            or SpeechRecognitionResultStatus.TimeoutExceeded
            or SpeechRecognitionResultStatus.PauseLimitExceeded)
        {
            StatusMessage = ReadyMessage;
            return;
        }

        StatusMessage = $"Reconhecimento interrompido: {args.Status}.";
        Failed?.Invoke(StatusMessage);
    }

    public void Dispose() => Cleanup();
}
